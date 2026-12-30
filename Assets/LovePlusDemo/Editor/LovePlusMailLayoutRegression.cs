using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusMailLayoutRegression
    {
        public static void RunFromCommandLine() => Run(inboxOnly: false);

        public static void RunInboxFromCommandLine() => Run(inboxOnly: true);

        private static void Run(bool inboxOnly)
        {
            var errors = new List<string>();
            var host = new GameObject("Mail Layout Regression", typeof(RectTransform), typeof(Canvas));
            var saves = Path.Combine(Path.GetTempPath(), "loveplus-mail-layout-" + Guid.NewGuid().ToString("N"));
            var previousHd = LovePlusHighDefinitionUi.Enabled;
            try
            {
                foreach (var height in new[] { 320f, 530f })
                foreach (var hd in new[] { false, true })
                {
                    LovePlusHighDefinitionUi.SetEnabled(hd);
                    ((RectTransform)host.transform).sizeDelta = new Vector2(240, height);
                    var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(saves));
                    var ui = host.AddComponent<LovePlusFriendMailUi>();
                    ui.Initialize(session, LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"), _ => { }, () => { });
                    ui.ShowMenu();
                    var icon = Find("Header Icon");
                    Check(icon.anchorMin == Vector2.up && icon.pivot == Vector2.up && icon.anchoredPosition == new Vector2(2, -2),
                        "Header icon must use 2px top-left padding");
                    Check(Mathf.Abs(icon.rect.width / icon.rect.height - 30f / 24) < .001f,
                        "Header icon must keep source aspect 30:24");
                    Check(icon.sizeDelta == new Vector2(34, 27.2f),
                        "Header icon must shrink by 2px width while retaining aspect");
                    var menu = Find("Pts_MailBtn00").GetComponent<LovePlusIconMenuItem>();
                    Check(menu.transform.Find("Icon Menu Visual").GetComponent<Graphic>()?.GetType().Name ==
                        "LovePlusTelephoneMenuFrame",
                        "Mailbox must use the shared telephone menu frame");
                    Check(menu.Label.text == "收件箱" && menu.Label.fontSize == 14,
                        "Mailbox labels must use the same readable live Chinese text style");
                    Check(((RectTransform)menu.transform).rect.height == 52,
                        "Mailbox menu must use the reduced shared Telephone height");
                    var inboxBounds = Bounds((RectTransform)menu.transform);
                    var writeBounds = Bounds(Find("Pts_MailBtn01"));
                    Check(Mathf.Abs(inboxBounds.yMin - writeBounds.yMax) < .01f &&
                        Mathf.Abs((inboxBounds.center.y + writeBounds.center.y) / 2 - 30) < .01f,
                        "The tighter Friend menu must retain its center and keep the hit areas separate.");
                    Check(menu.IconTransform.rect.height * menu.IconTransform.localScale.y <= 32 * .85f + .001f,
                        "Mailbox glyphs must keep their aspect within the enlarged shared bounds");
                    ui.ShowInbox();
                    Canvas.ForceUpdateCanvases();
                    var sortBounds = Bounds(Find("Pts_BtnSort1").Find("Touch") as RectTransform);
                    var frameBounds = Bounds(Find("Pts_Tel_Win04"));
                    Check(Mathf.Abs(sortBounds.xMax - frameBounds.xMax) < .01f && sortBounds.yMin > frameBounds.yMax &&
                        sortBounds.width < 52 && sortBounds.height < 34,
                        "Sort must shrink and remain aligned just above the frame.");
                    var debug = new GameObject("Debug Layout Probe", typeof(RectTransform)).GetComponent<RectTransform>();
                    debug.SetParent(host.transform, false);
                    debug.sizeDelta = new Vector2(36, 16); // Includes the debug button's shadow.
                    PositionDebug(debug, true);
                    Check(!Bounds(debug).Overlaps(sortBounds), "Mailbox DEBUG must not cover the sort action");
                    var viewport = Find("Inbox Viewport");
                    Check(viewport.rect.height >= height - 104,
                        "The inbox viewport must extend with the screen height.");
                    var empty = host.GetComponentsInChildren<Text>().Single(t => t.text == "没有收到的邮件");
                    Check(Vector3.Distance(empty.transform.TransformPoint(empty.rectTransform.rect.center),
                            viewport.position) < .01f && empty.alignment == TextAnchor.MiddleCenter,
                        "Empty message must be centered in the viewport");
                    var scroll = viewport.GetComponent<ScrollRect>();
                    Check(scroll.verticalScrollbar != null && !scroll.verticalScrollbar.gameObject.activeSelf,
                        "Empty inbox scrollbar must be bound but hidden");
                    for (var i = 0; i < 12; i++)
                    {
                        var mail = LovePlusGeneratedMailReceiver.TryReceive(session.Progression, session.ScenarioState, 0, 448, 0);
                        ui.SelectMail(mail.Id);
                    }
                    ui.ShowInbox();
                    Canvas.ForceUpdateCanvases();
                    viewport = Find("Inbox Viewport");
                    scroll = viewport.GetComponent<ScrollRect>();
                    Check(scroll.verticalScrollbar != null && scroll.verticalScrollbar.gameObject.activeSelf,
                        "Overflowing inbox needs a visible bound scrollbar");
                    Check(Mathf.Abs(scroll.verticalNormalizedPosition - 1) < .001f,
                        "Opening the inbox must start at the newest row, not at the bottom");
                    foreach (var text in viewport.GetComponentsInChildren<Text>())
                    {
                        var clip = text.transform.parent.GetComponent<RectMask2D>();
                        Check(clip != null && text.rectTransform.rect.width <= ((RectTransform)clip.transform).rect.width,
                            "Each sender/preview must be clipped inside its own white row");
                    }
                    if (scroll.verticalScrollbar != null)
                    {
                        scroll.verticalScrollbar.value = 0;
                        Canvas.ForceUpdateCanvases();
                        Check(scroll.content.anchoredPosition.y > 0, "Scrollbar must move the actual list content");
                    }
                    if (inboxOnly)
                    {
                        LovePlusCommunicationsUiSmokeTest.VerifySortConfirmation(ui);
                        ClearFixture(ui);
                        continue;
                    }
                    var replyMail = LovePlusGeneratedMailReceiver.TryReceive(session.Progression, session.ScenarioState, 0, 261, 0);
                    ui.SelectMail(replyMail.Id);
                    Canvas.ForceUpdateCanvases();
                    var paperBounds = Bounds(Find("Pic_Baloon_Base"));
                    var lockBounds = Bounds(Find("Pic_BtnLock"));
                    var deleteBounds = Bounds(Find("Pic_BtnDelete"));
                    Check(Mathf.Abs(deleteBounds.xMax - paperBounds.xMax) < .01f &&
                        deleteBounds.xMin - lockBounds.xMax >= 0 && deleteBounds.xMin - lockBounds.xMax <= 2.01f,
                        "Lock/delete must be adjacent and right-aligned to the letter frame");
                    Check(lockBounds.yMin >= paperBounds.yMax + 1 && deleteBounds.yMin >= paperBounds.yMax + 1,
                        "Letter toolbar must be above the frame without overlap");
                    Check(!Bounds(debug).Overlaps(lockBounds) && !Bounds(debug).Overlaps(deleteBounds),
                        "Mailbox DEBUG must not cover lock/delete");
                    var reply = host.GetComponentsInChildren<RectTransform>().FirstOrDefault(t => t.name == "Reply Button");
                    var back = Find("返回");
                    Check(back.GetComponent<LovePlusTexturedButton>() != null && back.anchorMin == Vector2.zero &&
                        back.pivot == Vector2.zero && back.anchoredPosition == Vector2.zero,
                        "Letter Back must use the shared bottom-left footer.");
                    Check(reply != null && reply.GetComponent<LovePlusTexturedButton>() != null,
                        "Reply must use the shared arced footer");
                    if (reply != null)
                    {
                        var bounds = Bounds(reply);
                        Check(bounds.yMax < paperBounds.yMin && Mathf.Abs(bounds.yMin + height / 2) < .01f &&
                            Mathf.Abs(bounds.xMax - 120) < .01f && reply.pivot == Vector2.right &&
                            reply.anchorMin == Vector2.right && reply.anchoredPosition == Vector2.zero,
                            "Reply must sit below the letter, flush with the bottom-right corner");
                        var replyLabel = reply.GetComponentInChildren<Text>();
                        Check(replyLabel != null && replyLabel.text == "回复" && replyLabel.alignment == TextAnchor.MiddleCenter,
                            "Reply must render centered simplified Chinese with the UI font");
                        Check(replyLabel != null && replyLabel.font == LovePlusFonts.Current(LovePlusFontRole.Interface),
                            "Reply must use the configured interface font.");
                        reply.GetComponent<Button>().onClick.Invoke();
                        Check(ui.CurrentPage == LovePlusFriendMailUi.Page.Reply, "Reply must open the response choices.");
                        var rows = CheckMailOptions(expectedCount: 2);
                        rows[1].onClick.Invoke();
                        var selected = CheckMailOptions(expectedCount: 2)[1];
                        Check(ui.SelectedPhrase == 1 && selected.Selected,
                            "The second shared row must select and highlight the second response.");
                        selected.GetComponentsInChildren<Button>().Single(button => button.transform.parent.name == "Emoji Button")
                            .onClick.Invoke();
                        Check(ui.transform.Find("Emoji Overlay") != null, "The selected shared row must still open the emoji picker.");
                        ui.Back();
                        Find("发送").GetComponent<LovePlusTexturedButton>().onClick.Invoke();
                        var dialog = ui.GetComponentInChildren<LovePlusInformationDialog>();
                        Check(dialog != null && dialog.ConfirmButton.isActiveAndEnabled &&
                            dialog.CancelButton.isActiveAndEnabled, "Reply confirmation must use the shared dialog and buttons.");
                        dialog?.CancelButton.onClick.Invoke();
                        Check(!ui.HasConfirmation && ui.SelectedPhrase == 1,
                            "Cancelling must return to the selected reply without sending.");
                    }
                    session.Progression.FriendMode.Communications.ReceiveNative(0, 448, 0, 0);
                    session.Progression.FriendMode.Communications.ReceiveNative(2, 448, 0, 0);

                    // Verify Photo Mail attachment clip (Pts_Sel_Fol01 Pic_Clip), sprite toolbar button (Pts_BtnAttach),
                    // and Mail_Pic_Flame (256x256) upper-screen viewer with hidden lower chrome & tap-anywhere close.
                    var samplePhoto = new Texture2D(200, 200, TextureFormat.RGBA32, false);
                    var samplePixels = Enumerable.Repeat(new Color32(236, 168, 186, 255), 200 * 200).ToArray();
                    samplePhoto.SetPixels32(samplePixels);
                    samplePhoto.Apply(false, false);
                    var samplePng = samplePhoto.EncodeToPNG();
                    UnityEngine.Object.DestroyImmediate(samplePhoto);

                    var photoMail = session.Progression.FriendMode.Communications.ReceiveNative(0, 0x590, 0, 0);
                    photoMail.ObserveNativeAttachment(true);
                    var photoAlbum = new LovePlusPhotoAlbum(Path.Combine(saves, "photos-" + height + "-" + hd));
                    photoAlbum.SaveGeneratedPhotoMail(samplePng, new DateTime(2026, 10, 14, 12, 0, 0),
                        0, 200, 200, photoMail.NativeSlotIndex, "照片邮件 10/14 12:00");
                    var photoEntry = photoAlbum.Read().Single();
                    ui.ConfigureAttachments(m => m.Id == photoMail.Id ? photoEntry : null);

                    ui.ShowInbox();
                    Canvas.ForceUpdateCanvases();
                    var photoRow = Find("Mail " + photoMail.Id);
                    var clipRect = photoRow.Find("Clip") as RectTransform;
                    Check(clipRect != null && clipRect.gameObject.activeInHierarchy &&
                        clipRect.anchoredPosition == new Vector2(82, 9) && clipRect.sizeDelta == new Vector2(18, 19) &&
                        clipRect.GetComponent<RawImage>()?.texture != null,
                        "Inbox row with photo attachment must display 18x19 Pic_Clip at (82, 9)");

                    ui.SelectMail(photoMail.Id);
                    Canvas.ForceUpdateCanvases();
                    var attachBtn = Find("Pts_BtnAttach");
                    Check(attachBtn != null && attachBtn.gameObject.activeInHierarchy &&
                        attachBtn.sizeDelta == new Vector2(52, 34) &&
                        Mathf.Approximately(attachBtn.anchoredPosition.y, 137f) &&
                        attachBtn.GetComponentsInChildren<Text>(true).Length == 0,
                        "Letter toolbar must display graphical 52x34 Pts_BtnAttach without a fake text label");
                    var attachPaperBounds = Bounds(Find("Pic_Baloon_Base"));
                    Check(Bounds(attachBtn).yMin >= attachPaperBounds.yMax + 1,
                        "Pts_BtnAttach must sit cleanly above the stationery balloon");

                    attachBtn.Find("Touch").GetComponent<Button>().onClick.Invoke();
                    Canvas.ForceUpdateCanvases();
                    var attachOverlay = ui.transform.Find("Attachment Overlay") as RectTransform;
                    var picFlame = attachOverlay?.Find("Attachment Frame/Mail_Pic_Flame") as RectTransform;
                    var picPhoto = attachOverlay?.Find("Attachment Frame/Attachment Photo Clip/Attachment Photo") as RectTransform;
                    Check(ui.IsAttachmentViewerOpen && attachOverlay != null &&
                        picFlame != null && picFlame.sizeDelta == new Vector2(256, 256) && picFlame.GetComponent<RawImage>()?.texture != null &&
                        picPhoto != null && picPhoto.sizeDelta == new Vector2(200, 200),
                        "Clicking Pts_BtnAttach must open 200x200 photo framed by 256x256 Mail_Pic_Flame");
                    var letterLayoutNow = ui.transform.Find("Mail Letter/Letter Layout");
                    Check(letterLayoutNow != null &&
                        !letterLayoutNow.Find("Pts_BtnLock").gameObject.activeSelf &&
                        !letterLayoutNow.Find("Pts_BtnDelete").gameObject.activeSelf &&
                        !letterLayoutNow.Find("Pts_BtnAttach").gameObject.activeSelf &&
                        !ui.transform.Find("Mail Letter/返回").gameObject.activeSelf,
                        "Photo viewer must hide lower toolbar and footer controls over the stationery paper");

                    attachOverlay?.Find("Modal Input Blocker")?.GetComponent<Button>()?.onClick.Invoke();
                    Canvas.ForceUpdateCanvases();
                    Check(!ui.IsAttachmentViewerOpen && ui.CurrentPage == LovePlusFriendMailUi.Page.Letter &&
                        ui.transform.Find("Attachment Overlay") == null &&
                        letterLayoutNow != null && letterLayoutNow.Find("Pts_BtnAttach").gameObject.activeSelf &&
                        ui.transform.Find("Mail Letter/返回").gameObject.activeSelf,
                        "Tapping anywhere on the photo viewer must close it and restore Letter toolbar and footers");

                    // Also verify Back() while viewer is open closes viewer back to Letter rather than popping to Inbox.
                    Find("Pts_BtnAttach").Find("Touch").GetComponent<Button>().onClick.Invoke();
                    Check(ui.IsAttachmentViewerOpen, "Pts_BtnAttach must reopen photo viewer");
                    ui.Back();
                    Check(!ui.IsAttachmentViewerOpen && ui.CurrentPage == LovePlusFriendMailUi.Page.Letter,
                        "Back() during photo viewer must return to Page.Letter instead of Page.Inbox");

                    ui.ShowContacts();
                    var confirm = Find("确定").GetComponent<LovePlusTexturedButton>();
                    Check(!confirm.interactable, "Multiple contacts require a selection before the confirm button is enabled.");
                    var contact = Find("Mail Contact 2").GetComponent<LovePlusIconMenuItem>();
                    Check(contact != null && contact.IconTransform.rect.height > 28 &&
                        Mathf.Approximately(contact.IconTransform.anchoredPosition.x, 36),
                        "The contact avatar must be enlarged and centered on the shared badge.");
                    contact?.onClick.Invoke();
                    Check(confirm.interactable && ui.CurrentPage == LovePlusFriendMailUi.Page.Contacts,
                        "Selecting a contact should enable the footer without opening compose.");
                    confirm.onClick.Invoke();
                    Check(ui.CurrentPage == LovePlusFriendMailUi.Page.Compose, "Contact confirmation must open compose.");
                    CheckMailOptions(expectedCount: 3);
                    PositionDebug(debug, false);
                    Check(debug.anchorMin == new Vector2(.5f, .5f) && debug.anchoredPosition == new Vector2(92, 140),
                        "Leaving mail must restore the gameplay debug position");
                    ClearFixture(ui);
                }
                if (errors.Count > 0) throw new InvalidOperationException(string.Join("\n", errors.Distinct()));
                Debug.Log("LOVEPLUS_MAIL_LAYOUT_REGRESSION_OK");
            }
            finally
            {
                LovePlusHighDefinitionUi.SetEnabled(previousHd);
                UnityEngine.Object.DestroyImmediate(host);
                if (Directory.Exists(saves)) Directory.Delete(saves, true);
            }

            RectTransform Find(string name) => host.GetComponentsInChildren<RectTransform>().First(t => t.name == name);
            LovePlusOptionMenuItem[] CheckMailOptions(int expectedCount)
            {
                var panel = Find("Compose Panel");
                Check(panel.GetComponent<LovePlusWindowFrame>() != null && panel.Find("Inventory Pattern") == null,
                    "The mail options must use a shared glass window.");
                var rows = panel.GetComponentsInChildren<LovePlusOptionMenuItem>();
                Check(rows.Length == expectedCount, "The shared panel must have one row for each available phrase.");
                for (var i = 0; i < rows.Length; i++)
                {
                    var rect = (RectTransform)rows[i].transform;
                    Check(rows[i].GetComponentInChildren<LovePlusMailMenuFrame>() != null &&
                        rect.anchorMin == new Vector2(.5f, 1) && rect.anchorMax == rect.anchorMin &&
                        Mathf.Abs(Bounds(panel).yMax - Bounds(rect).yMax - (12 + i * 34)) < .01f,
                        "Each mail-styled row must line up from the top, with a two-unit gap between hit areas.");
                }
                return rows;
            }

            void ClearFixture(LovePlusFriendMailUi ui)
            {
                foreach (Transform child in host.transform.Cast<Transform>().ToArray())
                    UnityEngine.Object.DestroyImmediate(child.gameObject);
                UnityEngine.Object.DestroyImmediate(ui);
            }
            void PositionDebug(RectTransform rect, bool visible) => typeof(LovePlusFriendMailUi)
                .GetMethod("PositionDebugToggle", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                .Invoke(null, new object[] { rect, visible });
            Rect Bounds(RectTransform rect)
            {
                var corners = new Vector3[4];
                rect.GetWorldCorners(corners);
                var min = host.transform.InverseTransformPoint(corners[0]);
                var max = host.transform.InverseTransformPoint(corners[2]);
                return UnityEngine.Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            }
            void Check(bool condition, string message) { if (!condition) errors.Add(message); }
        }
    }
}
