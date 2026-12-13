using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusMailComposePresentationSmokeTest
    {
        // Uses isolated sessions and a render target, never a player save. Graphics required.
        public static void RunFromCommandLine()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("Mail presentation smoke requires graphics.");
            var output = Path.GetFullPath("Builds/Validation/mail-compose");
            Directory.CreateDirectory(output);
            var saves = Path.Combine(Path.GetTempPath(), "loveplus-compose-" + Guid.NewGuid().ToString("N"));
            var root = new GameObject("Mail Presentation", typeof(RectTransform), typeof(Canvas));
            var cameraRoot = new GameObject("Mail Presentation Camera", typeof(Camera));
            var previous = LovePlusHighDefinitionUi.Enabled;
            var previousTarget = RenderTexture.active;
            RenderTexture target = null;
            Texture2D pixels = null;
            try
            {
                var camera = cameraRoot.GetComponent<Camera>();
                camera.transform.position = new Vector3(0, 0, -10);
                camera.orthographic = true;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.55f, .67f, .72f);
                camera.cullingMask = 1 << 30;
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = camera;
                canvas.scaleFactor = 3; // Rasterize dynamic glyphs at the actual capture density.
                var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(saves));
                session.Progression.Relationship(0).SetCharacterType(0);
                session.Progression.LoverMode.CompleteConfession(0, session.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2012, 4, 8, LovePlusOriginalCalendarDateSeed.Id));
                session.Progression.CommitPlayerActive(LovePlusPlayerActiveState.Restore(new LovePlusPlayerActiveSnapshot
                    { current = 32, base_maximum = 34 }));
                var ui = root.AddComponent<LovePlusFriendMailUi>();
                ui.Initialize(session, LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/LovePlusMailSC-Regular"), _ => { }, () => { });
                foreach (var height in new[] { 320, 426, 530 })
                foreach (var hd in new[] { false, true })
                {
                    LovePlusHighDefinitionUi.SetEnabled(hd);
                    ((RectTransform)root.transform).sizeDelta = new Vector2(240, height);
                    camera.orthographicSize = height / 2f;
                    target = new RenderTexture(720, height * 3, 24);
                    pixels = new Texture2D(720, height * 3, TextureFormat.RGB24, false);
                    camera.targetTexture = target;
                    ui.ShowMenu();
                    Need(Find("Pts_MailBtn03").GetComponentsInChildren<Text>().Any(t => t.text == "铃声设定"), "Ringtone label must use live Chinese text.");
                    var writeY = Find("Pts_MailBtn01").anchoredPosition.y;
                    Need(Find("Pts_MailBtn00").anchoredPosition.y - writeY == 52 &&
                        writeY - Find("Pts_MailBtn03").anchoredPosition.y == 52,
                        "The Lover mail menu must use the tighter spacing for all three rows.");
                    Capture("menu");
                    foreach (var label in root.GetComponentsInChildren<LovePlusIconMenuItem>().Select(item => item.Label))
                    {
                        var textMesh = label.canvasRenderer.GetMesh();
                        try
                        {
                            Need(textMesh != null && textMesh.vertexCount > 0, "Menu label glyphs must actually render, not truncate to an empty mesh.");
                            Need(textMesh.bounds.center.magnitude < 1, "Menu glyphs must be centered inside their text container.");
                            Need(label.fontSize == 14 && Mathf.Abs(label.rectTransform.anchoredPosition.y - 2.5f * 52 / 58) < .01f,
                                "Mail menu labels must follow the reduced shared Telephone geometry.");
                        }
                        finally { if (textMesh != null) UnityEngine.Object.DestroyImmediate(textMesh); }
                    }
                    foreach (var icon in root.GetComponentsInChildren<LovePlusHighDefinitionUiRawImage>().Where(image => image.name == "Icon"))
                    {
                        var mesh = icon.canvasRenderer.GetMesh();
                        try
                        {
                            Need(mesh.vertexCount > 0, "Menu glyph mesh is missing.");
                            var uv = mesh.uv;
                            var sampledAspect = (uv.Max(v => v.x) - uv.Min(v => v.x)) * icon.mainTexture.width /
                                ((uv.Max(v => v.y) - uv.Min(v => v.y)) * icon.mainTexture.height);
                            Need(Mathf.Abs(mesh.bounds.size.x / mesh.bounds.size.y / sampledAspect - 1) < .01f,
                                "Original and HD standalone glyphs must preserve the sampled artwork aspect.");
                        }
                        finally { UnityEngine.Object.DestroyImmediate(mesh); }
                    }
                    ui.ShowContacts();
                    Need(Tabs() == 3, "Ordinary Lover compose must show three available categories, not a locked Special tab.");
                    Need(Find("Compose Panel") != null, "Compose must use its shared two-part panel.");
                    Need(Find("Compose Previous") != null && Find("Compose Next") != null, "Compose requires both tab arrows.");
                    Click("Compose Previous");
                    Need(Find("Compose Category 2") != null, "Left navigation must wrap to mood.");
                    Need(root.GetComponentsInChildren<RectTransform>().Count(t => t.name == "Pts_Mail_Btn02") == 5, "Mood must retain all five choices.");
                    Capture("mood");
                    CheckPanel();
                    Click("Compose Next");
                    Click("Compose Category 1");
                    ui.SelectPhrase(0);
                    var id = LovePlusLoverMailComposeTransaction.Options(1, session.Progression, session.ScenarioState)[0];
                    Need(Find("AP Projected").GetComponent<Text>().text == (32 - LovePlusLoverMailComposeTransaction.Cost(id, -1)).ToString(), "Projected AP must come from the real selected phrase cost.");
                    Need(Find("AP Current").GetComponent<Text>().text == "32" && Find("AP Maximum").GetComponent<Text>().text == "/34", "Current AP and maximum must remain separate.");
                    var selected = ui.SelectedPhrase;
                    LovePlusHighDefinitionUi.SetEnabled(!hd);
                    Need(ui.SelectedPhrase == selected && session.Progression.PlayerActive.Effective == 32, "HD toggle must preserve selection and AP.");
                    LovePlusHighDefinitionUi.SetEnabled(hd);
                    Capture("love-selected");
                    ui.OpenEmoji(0); ui.SelectEmoji(0); ui.SelectEmoji(0);
                    Need(Find("AP Projected").GetComponent<Text>().text == (32 - LovePlusLoverMailComposeTransaction.Cost(id, 0)).ToString(), "Emoji cost must refresh projected AP.");
                    ui.RequestSend(); ui.ConfirmOperation(false);
                    Need(session.Progression.PlayerActive.Effective == 32 && ui.SelectedPhrase == 0, "Cancelled confirmation must keep AP and selection.");
                    var friend = new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(saves, "friend")));
                    var incoming = LovePlusGeneratedMailReceiver.TryReceive(friend.Progression, friend.ScenarioState, 0, 261, 0);
                    ui.BindSession(friend); ui.ShowMenu(); Capture("friend-menu");
                    ui.SelectMail(incoming.Id); ui.BeginReply(); ui.SelectPhrase(0);
                    Need(Find("Compose Panel").GetComponent<LovePlusWindowFrame>() != null && Find("Compose Tab Stack") == null,
                        "Friend reply must use a shared window without category tabs.");
                    Capture("friend-reply");
                    ui.RequestSend(); ui.ConfirmOperation(false);
                    Need(friend.Progression.FriendMode.Communications.NativeOrder(LovePlusFriendMailDirection.Outgoing).Count() == 0, "Cancelled Friend reply must not send mail.");
                    ui.BindSession(session);
                    UnityEngine.Object.DestroyImmediate(target); target = null;
                    UnityEngine.Object.DestroyImmediate(pixels); pixels = null;
                }
                var appointments = session.Progression.LoverMode.Appointments.CaptureSnapshot();
                appointments.records[0].date = "2012-04-08T12:00:00.0000000"; appointments.records[0].native_empty_date_known=false;
                appointments.records[0].status = 6;
                session.Progression.LoverMode.CommitAppointments(LovePlusLoverAppointmentState.Restore(appointments));
                new LovePlusLoverMailNotificationState(session.ScenarioState).ObservePrivateFlag(17, false);
                ui.ShowContacts(); Need(Tabs() == 4, "Completed date must expose Special before the follow-up mail is sent.");
                ui.SelectComposeCategory(3); ui.SelectPhrase(0);
                new LovePlusLoverMailNotificationState(session.ScenarioState).ObservePrivateFlag(17, true);
                ui.SelectComposeCategory(0);
                Need(Tabs() == 3, "Sent follow-up mail must remove Special again.");
                Debug.Log("LOVEPLUS_MAIL_COMPOSE_PRESENTATION_OK: 3 aspect ratios, original/HD, category gates, arrows, phrase/emoji AP preview and cancel isolation.");

                int Tabs() => root.GetComponentsInChildren<RectTransform>().Count(t => t.name.StartsWith("Compose Category "));
                RectTransform Find(string name) => root.GetComponentsInChildren<RectTransform>().FirstOrDefault(t => t.name == name);
                void Click(string name) => Find(name).GetComponentInChildren<Button>().onClick.Invoke();
                void CheckPanel()
                {
                    var panel = Find("Compose Panel");
                    var stack = Find("Compose Tab Stack");
                    foreach (var tab in root.GetComponentsInChildren<RectTransform>().Where(t => t.name.StartsWith("Compose Category ")))
                    {
                        var left = stack.InverseTransformPoint(tab.TransformPoint(tab.rect.min));
                        var right = stack.InverseTransformPoint(tab.TransformPoint(tab.rect.max));
                        Need(left.x >= stack.rect.xMin && right.x <= stack.rect.xMax, "Tab side outlines must fit completely between the arrows.");
                        var bottom = panel.InverseTransformPoint(tab.TransformPoint(new Vector2(0, tab.rect.yMin))).y;
                        var visibleBottom = panel.InverseTransformPoint(stack.TransformPoint(new Vector2(0, stack.rect.yMin))).y;
                        Need(Mathf.Abs(visibleBottom - bottom - 4) < .01f, "Four pixels of each tab bottom must sink behind the divider.");
                        Need(Mathf.Abs(visibleBottom - 76.5f) < .01f, "The clip must end at the divider's upper edge.");
                        Need(tab.rect.width <= 66 && tab.GetComponentInChildren<Text>().fontSize == 12, "Tabs and labels must retain their smaller dimensions.");
                    }
                    var first = root.GetComponentsInChildren<RectTransform>().First(t => t.name == "Pts_Mail_Btn02");
                    var firstTop = panel.InverseTransformPoint(first.TransformPoint(new Vector2(0, first.rect.yMax))).y;
                    Need(75.5f - firstTop >= 8, "The first option needs at least eight pixels of padding below the divider.");
                    foreach (var name in new[] { "Compose Previous", "Compose Next" })
                    {
                        var arrow = Find(name);
                        var edge = panel.InverseTransformPoint(arrow.TransformPoint(new Vector2(name == "Compose Previous" ? arrow.rect.xMin : arrow.rect.xMax, 0))).x;
                        Need(112 - Mathf.Abs(edge) >= 8, "Arrows need at least five pixels of padding inside the three-pixel frame.");
                    }
                    var background = camera.backgroundColor;
                    try
                    {
                        camera.backgroundColor = Color.black; Read();
                        var dark = Sample(107, 0);
                        foreach (var x in new[] { -111.5f, -110.5f, -109.5f })
                            Gray(Sample(x, 0), "The full three-pixel border must be #BABABA.");
                        foreach (var y in new[] { 76f })
                            Gray(Sample(0, y), "The one-pixel divider must be #BABABA.");
                        foreach (var x in new[] { 103f, 104f, 105f })
                            Need(Sample(x, 0).r - dark.r > .3f, "Translucent white squares must span three logical pixels and remain distinct from the fill.");
                        foreach (var x in new[] { 103f, 104f, 105f })
                            Need(Sample(x, 74).r - Sample(107, 74).r > .3f, "The top white-square row must continue right up to the divider.");
                        camera.backgroundColor = Color.white; Read();
                        var light = Sample(107, 0);
                        Need(light.r - dark.r > .35f, "The body must reveal the background; an opaque backing defeats fill alpha.");
                    }
                    finally { camera.backgroundColor = background; }

                    void Read()
                    {
                        camera.Render(); RenderTexture.active = target;
                        pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
                    }
                    Color Sample(float x, float y)
                    {
                        var pixel = camera.WorldToScreenPoint(panel.TransformPoint(new Vector2(x, y)));
                        return pixels.GetPixel(Mathf.RoundToInt(pixel.x), Mathf.RoundToInt(pixel.y));
                    }
                    void Gray(Color sample, string message)
                    {
                        Need(Mathf.Abs(sample.r - 186f / 255) < .02f && Mathf.Abs(sample.g - sample.r) < .01f &&
                            Mathf.Abs(sample.b - sample.r) < .01f, message);
                    }
                }
                void Capture(string name)
                {
                    foreach (var child in root.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 30;
                    Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = target;
                    foreach (var label in root.GetComponentsInChildren<Text>().Where(text => !string.IsNullOrWhiteSpace(text.text)))
                    {
                        var glyphs = label.canvasRenderer.GetMesh();
                        try { Need(glyphs != null && glyphs.vertexCount > 0, "Visible text produced no glyphs: " + label.name + " = " + label.text); }
                        finally { if (glyphs != null) UnityEngine.Object.DestroyImmediate(glyphs); }
                    }
                    pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
                    File.WriteAllBytes(Path.Combine(output, name + "-" + (int)((RectTransform)root.transform).rect.height + "-" + (LovePlusHighDefinitionUi.Enabled ? "hd" : "original") + ".png"), pixels.EncodeToPNG());
                }
            }
            finally
            {
                LovePlusHighDefinitionUi.SetEnabled(previous);
                RenderTexture.active = previousTarget;
                UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(cameraRoot);
                if (target != null) UnityEngine.Object.DestroyImmediate(target);
                if (pixels != null) UnityEngine.Object.DestroyImmediate(pixels);
                if (Directory.Exists(saves)) Directory.Delete(saves, true);
            }
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
