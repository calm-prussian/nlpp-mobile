using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusLoverMailUiSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static string output, previousRoot, previousContentRoot, failure, runtimeError, mailId, friendBaseline, loverBaseline;
        private static bool previousStartup, previousOptionsEnabled, stopping;
        private static EnterPlayModeOptions previousOptions;
        private static LovePlusDemoBootstrap host;
        private static double deadline;
        private static int stage;
        private static readonly DateTime MailClock = new DateTime(2012, 4, 8, 9, 0, 0);
        private static bool meetingReply;
        private static bool photoMailSmoke;
        private static double photoViewerFadeDeadline;
        private static int selectedReply;
        private static byte legacyResultKind;
        private static GameObject cameraRoot;
        private static RenderTexture target;

        //No -quit; this enters actual Play Mode and exits after verification.
        public static void RunFromCommandLine()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("Mail UI smoke needs a graphics device; omit -nographics.");
            meetingReply=Environment.GetEnvironmentVariable("LOVEPLUS_MAIL_MEETING_REPLY")=="1";
            photoMailSmoke=Environment.GetEnvironmentVariable("LOVEPLUS_MAIL_PHOTO_SMOKE")=="1";
            var legacyKind=Environment.GetEnvironmentVariable("LOVEPLUS_MAIL_LEGACY_RESULT");
            legacyResultKind=string.IsNullOrWhiteSpace(legacyKind)?(byte)0:byte.Parse(legacyKind);
            if(legacyResultKind!=0 && (legacyResultKind<11 || legacyResultKind>14 || meetingReply))
                throw new InvalidOperationException("Legacy result mail UI requires one original kind11..14 and no meeting reply.");
            selectedReply=Environment.GetEnvironmentVariable("LOVEPLUS_MAIL_MEETING_DECLINE")=="1"?190:189;
            output=Path.GetFullPath("Builds/tmp/lover-mail-ui/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            previousContentRoot=Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT");
            if(string.IsNullOrWhiteSpace(previousContentRoot))
            {
                var full=Path.GetFullPath("Builds/compiled/macos");
                var rom=Path.GetFullPath("resource/rom");
                if(LovePlus.Content.LovePlusResources.HasContentIndex(full) && File.Exists(Path.Combine(full,"catalog.json")))
                    Environment.SetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT",full);
                else if(File.Exists(Path.Combine(rom,"catalog.json")))
                    Environment.SetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT",rom);
            }
            previousRoot=Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT",Path.Combine(output,"saves"));
            previousStartup=LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests=false;
            previousOptionsEnabled=EditorSettings.enterPlayModeOptionsEnabled;
            previousOptions=EditorSettings.enterPlayModeOptions;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled=true;
            EditorSettings.enterPlayModeOptions=EnterPlayModeOptions.DisableDomainReload;
            stage=0;host=null;stopping=false;failure=null;runtimeError=null;
            Application.logMessageReceived+=OnLog;
            AssetDatabase.DisallowAutoRefresh();EditorApplication.LockReloadAssemblies();
            EditorApplication.playModeStateChanged+=Changed;
            EditorApplication.isPlaying=true;
        }

        private static void Changed(PlayModeStateChange change)
        {
            if(change==PlayModeStateChange.EnteredPlayMode)
            { deadline=EditorApplication.timeSinceStartup+600;EditorApplication.update+=Tick; }
            else if(change==PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged-=Changed;
                Application.logMessageReceived-=OnLog;
                Environment.SetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT",previousContentRoot);
                EditorApplication.UnlockReloadAssemblies();AssetDatabase.AllowAutoRefresh();
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT",previousRoot);
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests=previousStartup;
                EditorSettings.enterPlayModeOptionsEnabled=previousOptionsEnabled;
                EditorSettings.enterPlayModeOptions=previousOptions;
                File.WriteAllText(Path.Combine(output,"report.json"),JsonConvert.SerializeObject(new
                { passed=failure==null,failure,mailId,meetingReply,selectedReply,legacyResultKind,scope=legacyResultKind!=0 ? "Actual original result request -> idle RTM poll -> Home inbox -> pointer read -> disk reload; original template, no Friend relationship side effects; seeded producer fixture" : meetingReply ? "Actual Bootstrap Home -> meeting invitation -> reply189/190 -> slot2/confirmation queue -> save and disk reload; seeded receipt fixture" : "Actual Bootstrap Home button -> fixed original result mail -> pointer-read -> disk reload -> inbox -> Home; seeded receipt fixture, not a natural Date playthrough" },Formatting.Indented));
                Debug.Log((failure==null?"LOVEPLUS_LOVER_MAIL_UI_OK: ":"LOVEPLUS_LOVER_MAIL_UI_FAILED: "+failure)+output);
                EditorApplication.Exit(failure==null?0:1);
            }
        }

        private static void OnLog(string message,string stack,LogType type)
        {
            if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)
                runtimeError=message+"\n"+stack;
        }

        private static void Tick()
        {
            try
            {
                Require(runtimeError==null,"Runtime error: "+runtimeError);
                Require(EditorApplication.timeSinceStartup<deadline,"Mail UI timeout at "+stage);
                if(host==null)host=UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if(host==null||!Get<bool>("demoInitialized"))return;
                var session=Get<LovePlusPersistentSession>("persistentSession");
                if(stage==0)
                {
                    target=new RenderTexture(720,1592,24);
                    cameraRoot=new GameObject("Mail UI Input Camera",typeof(Camera));
                    var camera=cameraRoot.GetComponent<Camera>();camera.enabled=false;camera.targetTexture=target;
                    camera.transform.position=new Vector3(0,0,-10);
                    var canvas=Get<Canvas>("canvas");canvas.renderMode=RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera=camera;canvas.planeDistance=1;
                    Call("StopOriginalScenario",true);session.StartNewGame();
                    session.Progression.OpeningProfile.SetRoomStyle(1);
                    session.StoryMode.BeginOpening();session.StoryMode.CompleteOpening();
                    session.Progression.FriendMode.Complete(0);
                    session.Progression.LoverMode.CompleteConfession(0,session.Progression.Relationship(0),session.Progression.Calendar.OriginalDate);
                    session.StoryMode.CompleteFriendMode();
                    session.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag,1); LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(session.ScenarioState);
                    var scheduler=new LovePlusStoryModeSession(session.Progression,session.ScenarioState,session.StoryMode,LovePlusStoryModeDemoContent.Create());
                    Set("loverEditorClock", (Func<DateTime>)(() => MailClock));
                    scheduler.InitializeLoverHome(observedTime: MailClock);
                    var doc=LovePlusSaveCodec.Capture(session.Progression,session.ScenarioState,1,DateTimeOffset.UtcNow,session.StoryMode);
                    doc.progression.profile_confession_date=MailClock.ToString("O");
                    new LovePlusJsonSaveStore(Path.Combine(output,"saves")).Save(session.SlotName,doc);
                    Require(session.TryLoad(),"UI fixture save did not load");
                    Call("RecreateStoryModeSession");
                    stage=1;return;
                }
                if(stage==1)
                {
                    session.Progression.LoverMode.ApplyClockFeeling(240);
                    var snapshot=session.ScenarioState.CaptureSnapshot();
                    snapshot.random_state_words=new uint[]{123456789,362436069,521288629,999};
                    session.ScenarioState.RestoreSnapshot(snapshot);
                    var delivery=new LovePlusLoverResultMailDelivery(session.ScenarioState,session.Progression);
                    LovePlusFriendMail received;
                    if(photoMailSmoke)
                    {
                        session.Progression.LoverMode.AddFriendshipDelta(1000);
                        session.Progression.LoverMode.Appearance.EnsureInitializedForFashion(0u, 3u);
                        session.Progression.LoverMode.Appearance.flags_20c &= ~0x80u;
                        session.ScenarioState.WriteNativeValue(LovePlusLoverStatisticsState.ClockTotalsKnownKey, 1u);
                        session.ScenarioState.WriteNativeValue(LovePlusLoverStatisticsState.ClockTotalsKnownKey + 1u, 23u);
                        var preNotices = new LovePlusLoverMailNotificationState(session.ScenarioState);
                        foreach (var fixedId in new[] { 0x532, 0x545, 0x563 })
                            preNotices.ObserveReceived(fixedId, 0, true);
                        var photoClock = new DateTime(2012, 4, 8, 12, 15, 0);
                        Set("loverEditorClock", (Func<DateTime>)(() => photoClock));
                        LovePlusPhotoMailRules.StageExplicit(session.ScenarioState, photoClock, 0x597, 2);
                        var count = (int)Call("PollLoverResultMail", photoClock);
                        Require(count == 1, "PollLoverResultMail did not deliver isolated staged 0x597 Photo Mail");
                        received = session.Progression.FriendMode.Communications.Mail.Single(m => m.NativeMailId == 0x597);
                        Require(received.NativeHasAttachment && received.NativeDownloadedGroup == 2,
                            "0x597 Photo Mail missing NativeHasAttachment or NativeDownloadedGroup");
                        mailId = received.Id;
                        stage = 10; return;
                    }
                    else if(meetingReply)
                    {
                        new LovePlusLoverMailNotificationState(session.ScenarioState).ObservePrivateFlag(14,false);
                        received=delivery.AttemptMeeting(MailClock.Date.AddHours(8),false,false).Received;
                        delivery.ObserveMeetingHour(23); //Explicit fixture keeps the invitation open during the UI run.
                    }
                    else if(legacyResultKind!=0)
                    {
                        var fixtureClock=new DateTime(2012,4,8,12,0,0);
                        delivery.Poll(fixtureClock,true,false);
                        var requests=LovePlusLoverDateMailRequests.FromGameState(session.ScenarioState);
                        requests.Submit(legacyResultKind,0);requests.StoreInGameState(session.ScenarioState);
                        Require(requests.Count==1,"Legacy producer did not leave its actual pending request");
                        received=delivery.Poll(fixtureClock,true,false).Single();
                        Require(LovePlusLoverDateMailRequests.FromGameState(session.ScenarioState).Count==0,
                            "Delivered original result request remained pending");
                    }
                    else received=delivery.AttemptRequest(
                        new LovePlusLoverDateMailRequests.Request{girl=0,kind=5},new DateTime(2012,4,8,12,0,0),true,false).Received;
                    Require(received!=null,"Real fixed-mail receiver fixture failed");mailId=received.Id;
                    friendBaseline=FriendState(session);loverBaseline=JsonConvert.SerializeObject(session.Progression.LoverMode.CaptureSnapshot());
                    stage=2;return;
                }
                if(stage==10)
                {
                    var captureTask = Get<System.Threading.Tasks.Task>("activePhotoMailCaptureQueue");
                    if (captureTask != null && !captureTask.IsCompleted) return;
                    var incoming = session.Progression.FriendMode.Communications.Mail.Single(m => m.Id == mailId);
                    var entry = (LovePlusPhotoAlbumEntry)Call("ResolveLoverMailPhotoAttachment", incoming);
                    Require(entry != null && File.Exists(entry.ImagePath), "Offscreen 3D Photo Mail PNG was not written to PhotoAlbum");
                    var renderedBytes = File.ReadAllBytes(entry.ImagePath);
                    File.Copy(entry.ImagePath, Path.Combine(output, "rendered-photo-mail-200x200.png"), true);
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    Require(tex.LoadImage(renderedBytes) && tex.width == 200 && tex.height == 200,
                        $"Expected 200x200 Photo Mail PNG, got {tex.width}x{tex.height}");
                    var px = tex.GetPixels32();
                    UnityEngine.Object.DestroyImmediate(tex);
                    Require(px.All(c => c.a == 255), "Photo Mail PNG contains non-opaque alpha pixels");
                    var distinctColors = px.Select(c => ((int)c.r << 16) | ((int)c.g << 8) | c.b).Distinct().Count();
                    Require(distinctColors > 200, $"Photo Mail 3D render looks blank/flat (only {distinctColors} distinct RGB colors)");
                    friendBaseline = FriendState(session);
                    loverBaseline = JsonConvert.SerializeObject(session.Progression.LoverMode.CaptureSnapshot());
                    stage = 2; return;
                }
                if(stage==2)
                {
                    Call("ShowLoverNativeMail");
                    stage=3;return;
                }
                var ui=Get<LovePlusFriendMailUi>("loverNativeMailUi");
                if(stage==3)
                {
                    Require(ui!=null && ui.isActiveAndEnabled,"Home did not open the native mail menu.");
                    Require(!session.Progression.FriendMode.Communications.Mail.Single(m=>m.Id==mailId).IsRead,
                        "The isolated fixture did not start with unread mail.");
                    Require(ui.CurrentPage==LovePlusFriendMailUi.Page.Inbox &&
                        ui.GetComponentsInChildren<RawImage>().Count(image => image.name == "NEW") == 1,
                        "New mail must open the inbox with an unread badge and keep the message unread.");
                    ui.Back();
                    Require(ui.CurrentPage==LovePlusFriendMailUi.Page.Menu &&
                        ui.GetComponentsInChildren<RawImage>().Any(image => image.name == "NEW"),
                        "Backing out of the unread inbox should reveal the menu badge.");
                    ui.ShowInbox();
                    ui.SelectMail(mailId);
                    Require(ui.CurrentPage==LovePlusFriendMailUi.Page.Letter, "Selecting the message did not open the letter.");
                    stage=4;return;
                }
                if(stage==4)
                {
                    Require(session.Progression.FriendMode.Communications.Mail.Single(m=>m.Id==mailId).IsRead,"Letter did not set read");
                    Require(FriendState(session)==friendBaseline && JsonConvert.SerializeObject(session.Progression.LoverMode.CaptureSnapshot())==loverBaseline,
                        "Reading result mail mutated Friend counters or Lover relationship");
                    var disk=new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(output,"saves")),session.SlotName);
                    Require(disk.TryLoad() && !disk.Progression.FriendMode.Communications.Mail.Any(m=>m.Id==mailId && m.IsRead),
                        "Reading mail wrote to disk before a save.");
                    var body=ui.GetComponentsInChildren<Text>().Single(t=>t.name=="Mail Body");
                    Canvas.ForceUpdateCanvases();
                    Require(!body.text.Contains("▲"),"Unbound mail name token shown");
                    Capture("letter");
                    if(photoMailSmoke)
                    {
                        var attachBtn = ui.GetComponentsInChildren<RectTransform>(true).SingleOrDefault(r => r.name == "Pts_BtnAttach");
                        Require(attachBtn != null && attachBtn.gameObject.activeInHierarchy &&
                            attachBtn.GetComponentsInChildren<Text>(true).Length == 0,
                            "Letter page missing graphical Pts_BtnAttach button");
                        attachBtn.Find("Touch").GetComponent<Button>().onClick.Invoke();
                        photoViewerFadeDeadline = EditorApplication.timeSinceStartup + 0.35;
                        stage = 11; return;
                    }
                    if(meetingReply)
                    {
                        var reply = ui.GetComponentsInChildren<LovePlusTexturedButton>().Single(button => button.name == "Reply Button");
                        reply.onClick.Invoke();
                        Require(ui.CurrentPage==LovePlusFriendMailUi.Page.Reply,"The native reply page was not opened.");
                        var options = ui.GetComponentsInChildren<LovePlusOptionMenuItem>();
                        options[selectedReply==189 ? 0 : 1].onClick.Invoke();
                        Capture("reply-options");
                        ui.GetComponentsInChildren<LovePlusTexturedButton>().Single(button => button.name == "发送").onClick.Invoke();
                        Require(ui.HasConfirmation,"The native UI did not prompt for confirmation.");
                        Capture("reply-confirmation");
                        ui.GetComponentInChildren<LovePlusInformationDialog>().ConfirmButton.onClick.Invoke();
                        stage=7;return;
                    }
                    ui.Back();
                    stage=5;return;
                }
                if(stage==11)
                {
                    if (EditorApplication.timeSinceStartup < photoViewerFadeDeadline) return;
                    Require(ui.IsAttachmentViewerOpen, "Photo attachment viewer did not open");
                    var flame = ui.GetComponentsInChildren<RectTransform>(true).SingleOrDefault(r => r.name == "Mail_Pic_Flame");
                    var photo = ui.GetComponentsInChildren<RectTransform>(true).SingleOrDefault(r => r.name == "Attachment Photo");
                    Require(flame != null && flame.gameObject.activeInHierarchy && flame.sizeDelta == new Vector2(256, 256) &&
                        photo != null && photo.gameObject.activeInHierarchy && photo.sizeDelta == new Vector2(200, 200),
                        "Photo viewer missing 256x256 Mail_Pic_Flame or 200x200 Attachment Photo");
                    Capture("photo-viewer");
                    ui.transform.Find("Attachment Overlay/Modal Input Blocker").GetComponent<Button>().onClick.Invoke();
                    photoViewerFadeDeadline = EditorApplication.timeSinceStartup + 0.35;
                    stage = 12; return;
                }
                if(stage==12)
                {
                    if (EditorApplication.timeSinceStartup < photoViewerFadeDeadline) return;
                    Require(!ui.IsAttachmentViewerOpen && ui.CurrentPage == LovePlusFriendMailUi.Page.Letter,
                        "Tap-anywhere dismiss did not return cleanly to Page.Letter");
                    ui.Back();
                    stage = 5; return;
                }
                if(stage==7)
                {
                    var incoming=session.Progression.FriendMode.Communications.Mail.Single(m=>m.Id==mailId);
                    Require(incoming.IsReplied,"Actual reply did not submit the original response.");
                    Require(FriendState(session)==friendBaseline,"Reply applied Friend relationship effects");
                    var sent=session.Progression.FriendMode.Communications.Mail.Single(m=>m.Direction==LovePlusFriendMailDirection.Outgoing);
                    Require(sent.NativeMailId==selectedReply && sent.ParentSequence==incoming.NativeSequence,"Outgoing reply identity differs");
                    Require(session.Progression.FriendMode.Communications.PendingMail.Count==1,"Reply did not queue original confirmation");
                    Require(session.Progression.LoverMode.Appointments.Record(2).IsActive==(selectedReply==189),"Meeting acceptance/decline differs");
                    var disk=new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(output,"saves")),session.SlotName);
                    Require(disk.TryLoad() && !disk.Progression.FriendMode.Communications.Mail.Any(m=>m.Id==mailId && m.IsReplied),
                        "Replying to mail wrote to disk before a save.");
                    Capture("replied-letter");
                    stage=5;return;
                }
                if(stage==5)
                {
                    Require(ui.CurrentPage==LovePlusFriendMailUi.Page.Inbox,"Finishing the letter did not return to the inbox.");
                    Require(!ui.GetComponentsInChildren<RawImage>().Any(image => image.name == "NEW"),
                        "Reading the last unread letter must remove the inbox badge.");
                    ui.Back();
                    Require(ui.CurrentPage==LovePlusFriendMailUi.Page.Menu,"Inbox did not return to mail menu.");
                    Capture("menu");
                    ui.ShowFromRoom();
                    Require(ui.CurrentPage==LovePlusFriendMailUi.Page.Menu &&
                        !ui.GetComponentsInChildren<RawImage>().Any(image => image.name == "NEW"),
                        "With every message read, the room must open the mail menu without a badge.");
                    stage=6;return;
                }
                Call("SaveFromUi");
                Set("nextLoverMailPoll",float.MaxValue);
                Require(session.TryLoad() && session.Progression.FriendMode.Communications.Mail.Single(m=>m.Id==mailId).IsRead,
                    "Manually saved read mail failed disk reload.");
                if (meetingReply)
                    Require(session.Progression.FriendMode.Communications.Mail.Single(m=>m.Id==mailId).IsReplied &&
                        session.Progression.FriendMode.Communications.PendingMail.Count==1 &&
                        session.Progression.LoverMode.Appointments.Record(2).IsActive==(selectedReply==189),
                        "Manually saved meeting reply failed disk reload.");
                Call("BindLoverMailState");
                Require(Get<float>("nextLoverMailPoll")==0 &&
                    ReferenceEquals(Get<ScenarioGameState>("loverMailBoundState"),session.ScenarioState),
                    "Reload inherited the previous mail owner's lock or timer");
                Finish();
            }
            catch(Exception error){failure=error.ToString();Finish();}
        }

        private static string FriendState(LovePlusPersistentSession session)=>JsonConvert.SerializeObject(
            Enumerable.Range(0,3).Select(g=>session.Progression.Relationship((uint)g)).ToArray());
        private static void Capture(string name)
        {
            var canvas=Get<Canvas>("canvas");
            var inputCamera=canvas.worldCamera;
            var oldTarget=RenderTexture.active;
            foreach(var height in new[]{1280,1592})
            {
                var captureTarget=new RenderTexture(720,height,24);
                var pixels=new Texture2D(720,height,TextureFormat.RGBA32,false);
                var captureRoot=new GameObject("Mail UI Capture",typeof(Camera));
                var camera=captureRoot.GetComponent<Camera>();camera.enabled=false;
                camera.targetTexture=captureTarget;camera.cullingMask=~((1<<29)|(1<<30)|(1<<31));
                camera.transform.position=new Vector3(0,0,-10);
                try
                {
                    canvas.worldCamera=camera;
                    //CanvasScaler.Update is not a message receiver in this
                    //Unity UI package. Invoke its actual scaling operation.
                    typeof(CanvasScaler).GetMethod("Handle",Private).Invoke(canvas.GetComponent<CanvasScaler>(),null);
                    Canvas.ForceUpdateCanvases();Call("UpdateTitleFullscreenLayout");Canvas.ForceUpdateCanvases();
                    camera.Render();RenderTexture.active=captureTarget;
                    pixels.ReadPixels(new Rect(0,0,720,height),0,0);pixels.Apply();
                    File.WriteAllBytes(Path.Combine(output,name+"-"+height+".png"),pixels.EncodeToPNG());
                }
                finally
                {
                    canvas.worldCamera=inputCamera;RenderTexture.active=oldTarget;camera.targetTexture=null;
                    captureTarget.Release();UnityEngine.Object.DestroyImmediate(captureRoot);
                    UnityEngine.Object.DestroyImmediate(captureTarget);UnityEngine.Object.DestroyImmediate(pixels);
                }
            }
        }
        private static T Get<T>(string name)=>(T)typeof(LovePlusDemoBootstrap).GetField(name,Private).GetValue(host);
        private static void Set(string name,object value)=>typeof(LovePlusDemoBootstrap).GetField(name,Private).SetValue(host,value);
        private static object Call(string name,params object[] arguments)=>typeof(LovePlusDemoBootstrap).GetMethod(name,Private).Invoke(host,arguments);
        private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
        private static void Finish()
        {
            if(stopping)return;stopping=true;EditorApplication.update-=Tick;
            if(cameraRoot!=null){cameraRoot.GetComponent<Camera>().targetTexture=null;UnityEngine.Object.DestroyImmediate(cameraRoot);}
            if(target!=null){target.Release();UnityEngine.Object.DestroyImmediate(target);}
            EditorApplication.isPlaying=false;
        }
    }
}
