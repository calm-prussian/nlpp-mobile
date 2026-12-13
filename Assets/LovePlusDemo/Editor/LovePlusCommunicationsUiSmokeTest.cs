using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusCommunicationsUiSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = new GameObject("Communications UI Test");
            root.SetActive(false); // Do not run the full bootstrap Awake/startup.
            var canvasRoot = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
            var saves = Path.Combine(Path.GetTempPath(), "loveplus-mail-ui-" + Guid.NewGuid().ToString("N"));
            try
            {
                var bootstrap = root.AddComponent<LovePlusDemoBootstrap>();
                Set(bootstrap, "canvas", canvasRoot.GetComponent<Canvas>());
                var safeArea = new GameObject("Safe Area", typeof(RectTransform)).GetComponent<RectTransform>();
                safeArea.SetParent(canvasRoot.transform, false);
                Set(bootstrap, "safeAreaRoot", safeArea);
                Set(bootstrap, "uiFont", LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"));
                // Mail read/send callbacks use the real save path, including
                // shared gallery synchronization. Awake is deliberately skipped,
                // so initialize every persistence owner in this temporary root.
                var store = new LovePlusJsonSaveStore(saves);
                Set(bootstrap, "saveStore", store);
                Set(bootstrap, "gallerySaveRoot", saves);
                Set(bootstrap, "persistentSession", new LovePlusPersistentSession(store));
                Invoke(bootstrap, "CreateFriendCommunicationsScreens");
                var ui = Get<LovePlusFriendMailUi>(bootstrap, "friendMailUi");
                ui.ShowMenu();
                Require(ui.CurrentPage == LovePlusFriendMailUi.Page.Menu,
                    "Mailbox must enter its menu, not automatically open a letter");
                ui.ShowInbox();
                Require(ui.CurrentPage == LovePlusFriendMailUi.Page.Inbox,
                    "Empty inbox must render without reading mail");
                var session = Get<LovePlusPersistentSession>(bootstrap, "persistentSession");
                var box = session.Progression.FriendMode.Communications;
                session.Progression.Relationship(0).UnlockContact();
                Invoke(bootstrap, "RefreshFriendTelephoneScreen");
                foreach (var button in Get<Button[]>(bootstrap, "friendTelephoneButtons"))
                    Require(!button.interactable, "Legacy contact must not enable Friend telephone buttons");
                Invoke(bootstrap, "OpenFriendTelephoneFromRoom");
                Require(!Get<GameObject>(bootstrap, "friendTelephoneRoot").activeSelf,
                    "Original Friend menu cannot enter TelephoneSequence, even via a direct callback");
                // Exercise the actual host adapter, not just its pending-mail
                // model. Mail Home freezes at slot 0; slot 1 bypasses freeze.
                box.PendingMail.Enqueue(594, 0, new ScenarioGameState());
                Invoke(bootstrap, "UpdateFriendPendingMail");
                Require(box.PendingMail.ElapsedUnits == 0 && box.PendingMail.SuppressNextPulse,
                    "Mail page at slot 0 must latch native f8 without advancing the clock");
                session.Progression.Calendar.AdvanceDayPart();
                Invoke(bootstrap, "UpdateFriendPendingMail");
                Require(box.PendingMail.ElapsedUnits == 30000000 && box.PendingMail.SuppressNextPulse,
                    "Mail page at slot 1 must run its owner and retain f8 until a full pulse");
                var schedule = new GameObject("Schedule Page");
                schedule.transform.SetParent(canvasRoot.transform);
                Set(bootstrap, "dailyRoot", schedule);
                Get<GameObject>(bootstrap, "friendMailRoot").SetActive(false);
                Invoke(bootstrap, "UpdateFriendPendingMail");
                Require(box.PendingMail.ElapsedUnits == 60000000,
                    "Native mail owner must keep updating while its sibling schedule page is visible");
                Set(bootstrap, "profilePreviewOnly", true);
                Invoke(bootstrap, "UpdateFriendPendingMail");
                Require(box.PendingMail.ElapsedUnits == 60000000,
                    "Profile preview must not advance the persistent gameplay owner");
                Set(bootstrap, "profilePreviewOnly", false);
                schedule.SetActive(false);
                Invoke(bootstrap, "UpdateFriendPendingMail");
                Require(box.PendingMail.ElapsedUnits == 60000000,
                    "No gameplay page must not advance pending mail from a retained session");
                // Native 4b0b48 -> ExecEventStartUp/Command -> 4e5318 freezes
                // the calendar, but 288120 still runs mail at slots 1..3.
                var modeField = typeof(LovePlusDemoBootstrap).GetField("activePlayMode",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                Set(bootstrap, "scenarioSessionActive", true);
                foreach (var mode in new[] { "StoryOpening", "ScheduledEvent", "SceneReplay",
                    "ScriptBankReplay", "DailyActivity", "Story", "FriendTelephone" })
                {
                    modeField.SetValue(bootstrap, Enum.Parse(modeField.FieldType, mode));
                    var before = box.PendingMail.ElapsedUnits;
                    Invoke(bootstrap, "UpdateFriendPendingMail");
                    var gameplay = mode == "StoryOpening" || mode == "ScheduledEvent";
                    Require(box.PendingMail.ElapsedUnits == before + (gameplay ? 30000000 : 0),
                        "Friend event must update its mail sibling without advancing isolated replay: " + mode);
                }
                modeField.SetValue(bootstrap, Enum.Parse(modeField.FieldType, "ScheduledEvent"));
                foreach (var slot in new[] { 2, 3 })
                {
                    session.Progression.Calendar.AdvanceDayPart();
                    var before = box.PendingMail.ElapsedUnits;
                    Invoke(bootstrap, "UpdateFriendPendingMail");
                    Require(session.Progression.Calendar.DayPart == slot &&
                        box.PendingMail.ElapsedUnits == before + 30000000,
                        "Friend event must bypass calendar freeze at slot " + slot);
                }
                while (session.Progression.Calendar.DayPart != 0)
                    session.Progression.Calendar.AdvanceDayPart();
                var frozenBefore = box.PendingMail.ElapsedUnits;
                Invoke(bootstrap, "UpdateFriendPendingMail");
                Require(box.PendingMail.ElapsedUnits == frozenBefore && box.PendingMail.SuppressNextPulse,
                    "Event at slot 0 must freeze/latch f8, not treat every scenario as an unfrozen room");
                var phaseProperty = typeof(LovePlusStoryModeState).GetProperty("Phase");
                var previousPhase = session.StoryMode.Phase;
                phaseProperty.SetValue(session.StoryMode, LovePlusStoryModePhase.DayComplete);
                Invoke(bootstrap, "UpdateFriendPendingMail");
                Require(box.PendingMail.ElapsedUnits == frozenBefore,
                    "Completed owner slot 4 must not bypass event calendar freeze");
                phaseProperty.SetValue(session.StoryMode, previousPhase);
                Set(bootstrap, "scenarioSessionActive", false);
                session.Progression.Calendar.AdvanceDayPart();
                Invoke(bootstrap, "UpdateFriendPendingMail");
                Require(box.PendingMail.ElapsedUnits == frozenBefore,
                    "Finished scenario with no gameplay page must not keep a stale mail owner running");
                var resultPage = new GameObject("Estimate Page");
                resultPage.transform.SetParent(canvasRoot.transform);
                Set(bootstrap, "normalResultRoot", resultPage);
                Invoke(bootstrap, "UpdateFriendPendingMail");
                Require(box.PendingMail.ElapsedUnits == frozenBefore + 30000000,
                    "Estimate must update the persistent Mail sibling in slot 1 despite inherited freeze");
                phaseProperty.SetValue(session.StoryMode, LovePlusStoryModePhase.DayComplete);
                var resultBefore = box.PendingMail.ElapsedUnits;
                Invoke(bootstrap, "UpdateFriendPendingMail");
                Require(box.PendingMail.ElapsedUnits == resultBefore &&
                    LovePlusFriendTimeFlags.IsClockFrozen(session.ScenarioState),
                    "Estimate cannot clear inherited freeze when settlement advances to owner 4");
                LovePlusFriendTimeFlags.SetClockFrozen(session.ScenarioState, false);
                Invoke(bootstrap, "UpdateFriendPendingMail");
                Require(box.PendingMail.ElapsedUnits == resultBefore + 30000000,
                    "Unfrozen Estimate sentinel keeps the Mail sibling running");
                phaseProperty.SetValue(session.StoryMode, previousPhase);
                VerifyApplicationSuspendDoesNotPumpMail(bootstrap, session);
                resultPage.SetActive(false);
                Get<GameObject>(bootstrap, "friendMailRoot").SetActive(true);
                var introduction = box.ReceiveNative(0, 448, 0, 0);
                box.Delete(introduction.Id);
                var mail = box.ReceiveNative(0, 1, 0, 0);
                ui.ShowMenu();
                Require(!mail.IsRead, "Opening menu cannot read mail");
                ui.ShowInbox();
                Require(!mail.IsRead && ui.CurrentPage == LovePlusFriendMailUi.Page.Inbox,
                    "Opening the inbox must keep incoming mail unread until selected.");
                ui.SelectMail(mail.Id);
                Require(mail.IsRead && ui.CurrentPage == LovePlusFriendMailUi.Page.Letter,
                    "Explicit letter selection keeps the original record open and read");
                Invoke(ui, "ToggleProtection");
                Require(mail.IsProtected, "Protect must update the selected original record");
                Invoke(ui, "RequestDelete");
                Require(!ui.HasConfirmation && box.Mail.Contains(mail), "Protected mail cannot enter delete confirmation");
                Invoke(ui, "ToggleProtection");
                Require(!mail.IsProtected, "Protection can be explicitly released");
                Invoke(ui, "RequestDelete");
                Require(ui.HasConfirmation, "Unprotected mail deletion requires confirmation");
                ui.ConfirmOperation(false);
                Require(box.Mail.Contains(mail), "Cancel deletion must preserve the selected letter");
                ui.BeginReply();
                Require(ui.CurrentPage == LovePlusFriendMailUi.Page.Reply, "Native reply must be available");
                var beforeMail = box.Mail.Count;
                ui.SelectPhrase(0);
                Require(box.Mail.Count == beforeMail && !mail.IsReplied,
                    "Selecting a phrase cannot send a reply");
                ui.OpenEmoji(0);
                ui.SelectEmoji(2);
                Require(ui.transform.Find("Emoji Overlay") != null, "First emoji tap previews only");
                var emojiHint = ui.GetComponentsInChildren<LovePlusHighDefinitionUiRawImage>(true)
                    .First(value => value.name == "Pic_Emoji_Name");
                Require(emojiHint.texture == LovePlus.Content.LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/Mail/Emoji_Name_03"),
                    "Original 2eabec maps zero-based emoji selection to the one-based hint texture");
                Require(box.Mail.Count == beforeMail && !mail.IsReplied,
                    "Emoji preview must not send mail or apply reply effects");
                ui.SelectEmoji(2);
                Require(ui.transform.Find("Emoji Overlay") == null, "Second emoji tap commits selection");
                ui.RequestSend();
                Require(ui.HasConfirmation && box.Mail.Count == beforeMail, "Send requires confirmation");
                ui.ConfirmOperation(false);
                Require(box.Mail.Count == beforeMail && !mail.IsReplied, "Cancel cannot change mail");
                ui.RequestSend();
                ui.ConfirmOperation(true);
                Require(mail.IsReplied && box.Mail.Count == beforeMail + 1 &&
                    ui.CurrentPage == LovePlusFriendMailUi.Page.Inbox,
                    "Original reply state 9 returns to inbox state 8");
                ui.ConfirmOperation(true);
                Require(box.Mail.Count == beforeMail + 1, "Double reply confirmation cannot send twice");
                beforeMail = box.Mail.Count;
                ui.ShowContacts();
                ui.SelectContact(0);
                Require(ui.CurrentPage == LovePlusFriendMailUi.Page.Compose,
                    "Native enabled contact must enter the compose page");
                ui.SelectPhrase(0);
                ui.RequestSend();
                ui.ConfirmOperation(false);
                Require(box.Mail.Count == beforeMail, "Cancelled proactive mail cannot be stored");
                ui.RequestSend();
                ui.ConfirmOperation(true);
                Require(box.Mail.Count == beforeMail + 1 && ui.CurrentPage == LovePlusFriendMailUi.Page.Menu,
                    "Confirmed proactive mail stores once and returns to the native menu");
                ui.ConfirmOperation(true);
                Require(box.Mail.Count == beforeMail + 1, "Double confirmation cannot duplicate send");
                VerifyMailboxEntry(bootstrap, session, ui);
                var resultNotice = session.Progression.FriendMode.Communications.ReceiveNative(0, 1783, 0, 0);
                ui.SelectMail(resultNotice.Id);
                ui.ShowInbox();
                Require(ui.GetComponentsInChildren<Text>(true).Any(value => value.text == "同班同学"),
                    "Native 274b78/6cf1d8 must display the condition sender, not the related heroine, for ToDo result mail");
                VerifySortConfirmation(ui);
                VerifyLocalizedStoredBodies(bootstrap, session, saves);
                VerifyMailSessionSwitch(bootstrap, ui, saves);
                Debug.Log("LOVEPLUS_COMMUNICATIONS_UI_OK");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(canvasRoot);
                if (Directory.Exists(saves)) Directory.Delete(saves, true);
            }
        }

        private static void VerifyMailSessionSwitch(LovePlusDemoBootstrap bootstrap, LovePlusFriendMailUi ui, string saves)
        {
            // LoadSelectedSaveSlot replaces the persistent session; the UI was
            // created before file selection and must not keep the previous slot.
            var loaded = new LovePlusPersistentSession(new LovePlusJsonSaveStore(saves), "save03");
            var letter = loaded.Progression.FriendMode.Communications.ReceiveNative(2, 1783, 0, 0);
            Set(bootstrap, "persistentSession", loaded);
            Invoke(bootstrap, "OpenFriendMailFromRoom");
            Require(ReferenceEquals(Get<LovePlusPersistentSession>(ui, "session"), loaded) &&
                !letter.IsRead && ui.CurrentPage == LovePlusFriendMailUi.Page.Inbox,
                "Mailbox must bind the loaded save slot and display its unread inbox.");

            var fresh = new LovePlusPersistentSession(new LovePlusJsonSaveStore(saves), "save02");
            fresh.StartNewGame(new LovePlusPlayerProfile("相川", "太郎", "あいかわ", "たろう", 1, 1));
            Set(bootstrap, "persistentSession", fresh);
            Invoke(bootstrap, "OpenFriendMailFromRoom");
            Require(ReferenceEquals(Get<LovePlusPersistentSession>(ui, "session"), fresh) &&
                fresh.Progression.FriendMode.Communications.Mail.Count == 0 &&
                fresh.Progression.FriendMode.Communications.ContactMailFlags == 0 &&
                ui.CurrentPage == LovePlusFriendMailUi.Page.Menu &&
                Get<string>(ui, "selectedMailId") == null,
                "A fresh slot opened after a populated slot must keep its own empty mailbox and locked contacts");
            ui.ShowInbox();
            Require(ui.CurrentPage == LovePlusFriendMailUi.Page.Inbox &&
                ui.GetComponentsInChildren<Text>(true).Any(value => value.text == "没有收到的邮件") &&
                !ui.GetComponentsInChildren<RectTransform>(true).Any(value => value.name == "Mail " + letter.Id),
                "The empty slot must render the empty inbox without rows retained from the previous slot");

            Set(bootstrap, "persistentSession", loaded);
            Invoke(bootstrap, "OpenFriendMailFromRoom");
            ui.SelectMail(letter.Id);
            Require(ReferenceEquals(Get<LovePlusPersistentSession>(ui, "session"), loaded) &&
                ui.CurrentPage == LovePlusFriendMailUi.Page.Letter &&
                loaded.Progression.FriendMode.Communications.Mail.Count == 1 &&
                fresh.Progression.FriendMode.Communications.Mail.Count == 0,
                "Returning to the populated slot must preserve its mail without copying it into the fresh slot");
        }

        internal static void VerifySortConfirmation(LovePlusFriendMailUi ui)
        {
            var before = Get<int>(ui, "sortMode");
            Invoke(ui, "ShowSort");
            var dialog = ui.GetComponentInChildren<LovePlusInformationDialog>();
            Require(dialog != null && dialog.ConfirmButton.Label.text == "确定" && dialog.CancelButton.Label.text == "取消" &&
                dialog.GetComponentsInChildren<Text>().Count(label =>
                    (label.text == "时间戳" || label.text == "对方" || label.text == "锁定") && label.fontSize == 12) == 3,
                "Sort uses the shared dialog and buttons with the original rows and smaller live labels.");
            Require(ui.GetComponentsInChildren<RectTransform>(true).Single(value => value.name == "Pic_Box03_On").gameObject.activeInHierarchy,
                "Sort popup must make the original initially hidden selection pane visible");
            ui.GetComponentsInChildren<Button>(true).Single(value => value.transform.parent.name == "Bod_03").onClick.Invoke();
            Require(Get<int>(ui, "sortMode") == before, "Sort selection cannot apply before confirmation");
            dialog.CancelButton.onClick.Invoke();
            Require(Get<int>(ui, "sortMode") == before && ui.transform.Find("Sort Overlay") == null,
                "Cancelling sort must preserve the old mode and close the popup");
            Invoke(ui, "ShowSort");
            ui.GetComponentsInChildren<Button>(true).Single(value => value.transform.parent.name == "Bod_02").onClick.Invoke();
            ui.GetComponentInChildren<LovePlusInformationDialog>().ConfirmButton.onClick.Invoke();
            Require(Get<int>(ui, "sortMode") == 1 && ui.transform.Find("Sort Overlay") == null,
                "Confirming sender order must rebuild the inbox and close the popup");
        }

        private static void VerifyMailboxEntry(LovePlusDemoBootstrap bootstrap,
            LovePlusPersistentSession session, LovePlusFriendMailUi ui)
        {
            session.StartNewGame(new LovePlusPlayerProfile("相川", "太郎", "あいかわ", "たろう", 1, 1));
            var box = session.Progression.FriendMode.Communications;
            Invoke(bootstrap, "OpenFriendMailFromRoom");
            Require(ui.CurrentPage == LovePlusFriendMailUi.Page.Menu, "Empty mailbox enters menu");
            var older = box.ReceiveNative(0, 1, 0, 0);
            var newest = box.ReceiveNative(0, 2, 0, 0);
            Invoke(bootstrap, "OpenFriendMailFromRoom");
            Require(ui.CurrentPage == LovePlusFriendMailUi.Page.Inbox && !newest.IsRead && !older.IsRead,
                "Entering the mailbox with unread messages should open the inbox without reading them.");
            ui.SelectMail(newest.Id);
            Invoke(bootstrap, "OpenFriendMailFromRoom");
            Require(ui.CurrentPage == LovePlusFriendMailUi.Page.Inbox && !older.IsRead,
                "An older unread message should still open the inbox after the newest is read.");
            ui.SelectMail(older.Id);
            Invoke(bootstrap, "OpenFriendMailFromRoom");
            Require(ui.CurrentPage == LovePlusFriendMailUi.Page.Menu && newest.IsRead && older.IsRead,
                "Once all messages are read, the room should open the mail menu.");
        }

        private static void VerifyLocalizedStoredBodies(LovePlusDemoBootstrap bootstrap,
            LovePlusPersistentSession session, string saves)
        {
            var dictionary = LovePlusFriendMailCatalog.LoadFromResources();
            // Presentation fixtures only: selecting a saved fragment is NOT
            // counted as natural delivery or scheduler reachability.
            for (var girl = 0; girl < 3; girl++)
            {
                foreach (var token in girl == 1 ? new[] { "▲主人公＊▲", "▲凛▲" } : new[] { "▲主人公＊▲" })
                {
                    session.StartNewGame(new LovePlusPlayerProfile("相川", "太郎", "あいかわ", "たろう", 1, 1));
                    session.Progression.FriendMode.Communications.ReceiveNative(girl, 1821, 0, 0);
                    var row = dictionary.EntriesForGirl(girl).First(value =>
                        value.Text.Contains(token) && !value.Text.Contains("["));
                    var saved = session.Save();
                    saved.progression.friend_mode.mail[0].generated_selections = new[] { row.Index, 0, 0, 0 };
                    new LovePlusJsonSaveStore(saves).Save("autosave", saved);
                    Require(session.TryLoad(), "Display fixture must restore through real save codec");
                    var ui = Get<LovePlusFriendMailUi>(bootstrap, "friendMailUi");
                    ui.SelectMail(session.Progression.FriendMode.Communications.Mail[0].Id);
                    var displayed = ui.GetComponentsInChildren<Text>().First(value => value.name == "Mail Body").text;
                    var expected = row.Text.Replace("▲主人公＊▲", girl == 1 ? "相川" : "相川君")
                        .Replace("▲凛▲", "我") + "\n";
                    Require(displayed == expected, "Stored Chinese body/name failed at actual UI: " + displayed);
                    Debug.Log($"LOVEPLUS_MAIL_LOCALIZED_UI: girl={girl}, fragment={row.Index}, body={displayed}");
                }
            }
        }

        private static void VerifyApplicationSuspendDoesNotPumpMail(
            LovePlusDemoBootstrap bootstrap, LovePlusPersistentSession session)
        {
            var pending = session.Progression.FriendMode.Communications.PendingMail;
            var before = pending.ElapsedUnits;
            var count = pending.Count;
            var suppressed = pending.SuppressNextPulse;
            var frozen = LovePlusFriendTimeFlags.IsClockFrozen(session.ScenarioState);
            Invoke(bootstrap, "OnApplicationPause", true);
            for (var frame = 0; frame < 10; frame++)
                Invoke(bootstrap, "UpdateFriendPendingMail");
            Require(pending.ElapsedUnits == before && pending.Count == count &&
                pending.SuppressNextPulse == suppressed &&
                LovePlusFriendTimeFlags.IsClockFrozen(session.ScenarioState) == frozen,
                "Suspended application must not run Mail or invent a shared-clock freeze");
            Invoke(bootstrap, "OnApplicationPause", false);
            Require(pending.ElapsedUnits == before,
                "Resume cannot catch up pending-mail time for suspended frames");
            Invoke(bootstrap, "UpdateFriendPendingMail");
            Require(pending.ElapsedUnits == before + 30000000,
                "First resumed frame must advance exactly once, not replay background frames");
        }

        private static T Get<T>(object target, string name) =>
            (T)target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(target);
        private static void Set(object target, string name, object value) =>
            typeof(LovePlusDemoBootstrap).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(target, value);
        private static void Invoke(object target, string name, params object[] arguments) =>
            target.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(target, arguments);
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
