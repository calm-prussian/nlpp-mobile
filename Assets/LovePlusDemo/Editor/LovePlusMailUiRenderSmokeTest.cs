using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusMailUiRenderSmokeTest
    {
        [Serializable]
        private sealed class TextureCoverage
        {
            public string original;
            public string rendered;
            public string[] pages;
        }

        [Serializable]
        private sealed class CoverageReport
        {
            public string scope = "Visible textures in captured friend mailbox pages; not all stationery/personality variants";
            public TextureCoverage[] textures;
        }

        // Gate the Android mailbox build on behavior and dual-resource renders
        // in the same imported project state. Rendering requires graphics.
        public static void RunAndroidFromCommandLine()
        {
            RunFromCommandLine();
            LovePlusDemoBuilder.BuildAndroidDevelopmentExistingAssetsFromCommandLine();
        }

        public static void RunFromCommandLine()
        {
            LovePlusMailLayoutRegression.RunFromCommandLine();
            LovePlusCommunicationsUiSmokeTest.RunFromCommandLine();
            var cameraHost = new GameObject("Mailbox Render Camera");
            var canvasHost = new GameObject("Mailbox Render Canvas", typeof(RectTransform), typeof(Canvas));
            var output = "Builds/Validation/mail-ui";
            Directory.CreateDirectory(output);
            var saves = Path.Combine(Path.GetTempPath(), "loveplus-mail-render-" + Guid.NewGuid().ToString("N"));
            var previous = LovePlusHighDefinitionUi.Enabled;
            var previousTarget = RenderTexture.active;
            var target = new RenderTexture(720, 960, 24);
            var capture = new Texture2D(720, 960, TextureFormat.RGB24, false);
            var texturePages = new Dictionary<string, HashSet<string>>();
            var renderedTextures = new Dictionary<string, string>();
            try
            {
                var camera = cameraHost.AddComponent<Camera>();
                camera.transform.position = new Vector3(0, 0, -10);
                camera.orthographic = true;
                camera.orthographicSize = 160;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.68f, 0.8f, 0.8f);
                camera.cullingMask = 1 << 30;
                camera.targetTexture = target;
                var canvas = canvasHost.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = camera;
                canvas.scaleFactor = 3;
                ((RectTransform)canvasHost.transform).sizeDelta = new Vector2(240, 320);
                var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(saves));
                var box = session.Progression.FriendMode.Communications;
                LovePlusGeneratedMailReceiver.TryReceive(session.Progression, session.ScenarioState, 0, 448, 0);
                var mail = LovePlusGeneratedMailReceiver.TryReceive(session.Progression, session.ScenarioState, 0, 1, 0);
                var replyMail = LovePlusGeneratedMailReceiver.TryReceive(session.Progression, session.ScenarioState, 0, 261, 0);
                var ui = canvasHost.AddComponent<LovePlusFriendMailUi>();
                ui.Initialize(session, LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"), _ => { }, () => { });
                // Use a mix of read and unread mail in the list.
                ui.SelectMail(mail.Id);
                ui.SelectMail(replyMail.Id);
                for (var pass = 0; pass < 2; pass++)
                {
                    LovePlusHighDefinitionUi.SetEnabled(pass == 1);
                    ui.ShowMenu();
                    if (!canvasHost.GetComponentsInChildren<UnityEngine.UI.Text>().Any(t => t.text == "收件箱") ||
                        !canvasHost.GetComponentsInChildren<UnityEngine.UI.Text>().Any(t => t.text == "写邮件"))
                        throw new InvalidOperationException("Mailbox menu must retain readable live Chinese labels.");
                    Render("menu");
                    ui.ShowInbox(); Render("inbox");
                    typeof(LovePlusFriendMailUi).GetMethod("ShowSort", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(ui, null);
                    Render("sort");
                    ui.Back();
                    ui.SelectMail(mail.Id); Render("letter");
                    ui.SelectMail(replyMail.Id); Render("letter-replyable");
                    AssertToolbar(false);
                    typeof(LovePlusFriendMailUi).GetMethod("ToggleProtection", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(ui, null);
                    AssertToolbar(true);
                    Render("letter-protected");
                    typeof(LovePlusFriendMailUi).GetMethod("ToggleProtection", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(ui, null);
                    AssertToolbar(false);
                    ui.BeginReply(); Render("reply-options");
                    ui.ShowContacts(); Render("contacts");
                    ui.SelectContact(0); ui.SelectPhrase(0); Render("compose");
                    ui.OpenEmoji(0); Render("emoji");
                    ui.SelectEmoji(2); Render("emoji-preview");
                    ui.Back(); ui.RequestSend(); Render("confirmation");
                    ui.ConfirmOperation(false);
                }
                camera.orthographicSize = 265;
                ((RectTransform)canvasHost.transform).sizeDelta = new Vector2(240, 530);
                camera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(capture);
                target = new RenderTexture(720, 1590, 24);
                capture = new Texture2D(720, 1590, TextureFormat.RGB24, false);
                camera.targetTexture = target;
                var reviewRoot = new GameObject("Phone View", typeof(RectTransform)).GetComponent<RectTransform>();
                reviewRoot.SetParent(canvasHost.transform, false);
                reviewRoot.anchorMin = Vector2.zero;
                reviewRoot.anchorMax = Vector2.one;
                reviewRoot.offsetMin = reviewRoot.offsetMax = Vector2.zero;
                var roomClip = new GameObject("Room Background Clip", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
                roomClip.SetParent(reviewRoot, false);
                roomClip.anchorMin = Vector2.zero;
                roomClip.anchorMax = Vector2.one;
                roomClip.offsetMin = roomClip.offsetMax = Vector2.zero;
                var room = new GameObject("Room Background", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                room.transform.SetParent(roomClip, false);
                room.sprite = LovePlus.Content.LovePlusResources.Load<Sprite>("LovePlusDemo/HighDefinition/Backgrounds/bg_0001_30");
                if (room.sprite == null) throw new InvalidOperationException("Phone mail capture requires the winter day room background.");
                room.raycastTarget = false;
                roomClip.gameObject.AddComponent<LovePlusRoomBackdropCover>().Initialize(room);
                var mailRoot = new GameObject("Phone Mail", typeof(RectTransform)).GetComponent<RectTransform>();
                mailRoot.SetParent(reviewRoot, false);
                mailRoot.anchorMin = Vector2.zero;
                mailRoot.anchorMax = Vector2.one;
                mailRoot.offsetMin = mailRoot.offsetMax = Vector2.zero;
                ui.transform.Find("Mail " + ui.CurrentPage).gameObject.SetActive(false);
                ui = mailRoot.gameObject.AddComponent<LovePlusFriendMailUi>();
                var friend = new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(saves, "phone-friend")));
                var friendBox = friend.Progression.FriendMode.Communications;
                var plain = friendBox.ReceiveNative(2, 448, 0, 0);
                var replyable = friendBox.ReceiveNative(2, 261, 0, 0);
                friendBox.MarkRead(plain.Id);
                friendBox.MarkRead(replyable.Id);
                ui.Initialize(friend, LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"), _ => { }, () => { });
                foreach (var hd in new[] { false, true })
                {
                    LovePlusHighDefinitionUi.SetEnabled(hd);
                    ui.ShowMenu(); Render("phone-friend-menu");
                    ui.SelectMail(plain.Id); Render("phone-friend-letter");
                    if (ui.GetComponentsInChildren<Button>().Any(button => button.name == "Reply Button"))
                        throw new InvalidOperationException("Read-only mail must not have a Reply footer.");
                    ui.SelectMail(replyable.Id); Render("phone-friend-letter-replyable");
                    Control("Reply Button").onClick.Invoke();
                    ui.SelectPhrase(0); Render("phone-friend-reply");
                    Control("发送").onClick.Invoke();
                    Render("phone-friend-confirmation");
                    ui.GetComponentInChildren<LovePlusInformationDialog>().CancelButton.onClick.Invoke();
                    ui.ShowContacts(); Render("phone-friend-contacts");
                    Control("确定").onClick.Invoke();
                    ui.SelectPhrase(0); Render("phone-friend-compose");
                }
                var emptySession = new LovePlusPersistentSession(new LovePlusJsonSaveStore(saves));
                ui.BindSession(emptySession);
                foreach (var hd in new[] { false, true })
                {
                    LovePlusHighDefinitionUi.SetEnabled(hd);
                    ui.ShowMenu(); Render("phone-menu");
                    ui.ShowInbox(); Render("phone-empty");
                }
                for (var i = 0; i < 12; i++)
                {
                    var incoming = LovePlusGeneratedMailReceiver.TryReceive(emptySession.Progression, emptySession.ScenarioState, 0, 448, 0);
                    ui.SelectMail(incoming.Id);
                }
                foreach (var hd in new[] { false, true })
                {
                    LovePlusHighDefinitionUi.SetEnabled(hd);
                    ui.ShowInbox(); Render("phone-overflow");
                    canvasHost.GetComponentInChildren<UnityEngine.UI.ScrollRect>().verticalNormalizedPosition = .5f;
                    Render("phone-scrolled");
                }
                File.WriteAllText(output + "/hd-coverage.json", JsonUtility.ToJson(new CoverageReport
                {
                    textures = texturePages.OrderBy(pair => pair.Key).Select(pair => new TextureCoverage
                    {
                        original = pair.Key,
                        rendered = renderedTextures[pair.Key],
                        pages = pair.Value.OrderBy(value => value).ToArray()
                    }).ToArray()
                }, true));
                Debug.Log("LOVEPLUS_MAIL_UI_RENDER_OK");

                Button Control(string name) => ui.GetComponentsInChildren<Button>().Single(button => button.name == name);

                void AssertToolbar(bool isProtected)
                {
                    var lockBorder = ui.GetComponentsInChildren<Graphic>().Single(graphic => graphic.name == "Pic_BtnLock");
                    var delete = ui.GetComponentsInChildren<Button>().Single(button => button.transform.parent.name == "Pts_BtnDelete");
                    if (lockBorder.color.g != (isProtected ? 1f : 119f / 255) || delete.interactable == isProtected)
                        throw new InvalidOperationException("Letter protection must highlight the lock and disable deletion.");
                }

                void Render(string name)
                {
                    foreach (var child in canvasHost.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 30;
                    Canvas.ForceUpdateCanvases();
                    camera.Render();
                    if (LovePlusHighDefinitionUi.Enabled)
                        foreach (var image in canvasHost.GetComponentsInChildren<LovePlusHighDefinitionUiRawImage>())
                        {
                            if (image.texture == null || image.color.a <= 0) continue;
                            var source = AssetDatabase.GetAssetPath(image.texture);
                            if (!texturePages.TryGetValue(source, out var pages))
                                texturePages[source] = pages = new HashSet<string>();
                            pages.Add(name);
                            renderedTextures[source] = AssetDatabase.GetAssetPath(image.mainTexture);
                        }
                    RenderTexture.active = target;
                    capture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    capture.Apply();
                    var deleteFace = ui.GetComponentsInChildren<RectTransform>()
                        .FirstOrDefault(rect => rect.name == "Face" && rect.parent.name == "Pts_BtnDelete");
                    if (deleteFace != null && deleteFace.GetComponentInParent<CanvasGroup>() == null)
                    {
                        foreach (var x in new[] { -16, 16 })
                        foreach (var y in new[] { -7, 0, 7 })
                        {
                            var pixel = camera.WorldToScreenPoint(deleteFace.TransformPoint(new Vector3(x, y, 0)));
                            var color = capture.GetPixel(Mathf.RoundToInt(pixel.x), Mathf.RoundToInt(pixel.y));
                            if (color.r < .98f || color.g < .98f || color.b < .98f)
                                throw new InvalidOperationException("Delete face must render clean white around the glyph: " + name);
                        }
                    }
                    File.WriteAllBytes(output + "/" + name + (LovePlusHighDefinitionUi.Enabled ? "-hd" : "-original") + ".png", capture.EncodeToPNG());
                }
            }
            finally
            {
                LovePlusHighDefinitionUi.SetEnabled(previous);
                RenderTexture.active = previousTarget;
                UnityEngine.Object.DestroyImmediate(canvasHost);
                UnityEngine.Object.DestroyImmediate(cameraHost);
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(capture);
                if (Directory.Exists(saves)) Directory.Delete(saves, true);
            }
        }
    }
}
