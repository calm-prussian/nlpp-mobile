using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusCallingDateUiSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static string output, previousRoot, previousContentRoot, failure, runtimeError, mailId, friendBaseline, loverBaseline;
        private static bool previousStartup, previousOptionsEnabled, stopping, invitationDone;
        private static int invitationSelectors, giftClicks, freeTimeClicks;
        private static bool boxCaptured;
        private static bool callingSeen, callingNameOwnerChecked, callingConfessionReloadRequested;
        private static LovePlusScriptTextBank callingTextBank;
        private static int callingTextChecks;
        private static EnterPlayModeOptions previousOptions;
        private static LovePlusDemoBootstrap host;
        private static double deadline;
        private static int stage, dialogueLines, choiceClicks, fixtureGirl;
        private static bool outgoingMeeting;
        private static DateTime regularAppointmentDate;
        private static byte expectedIncoming=17;
        private static DateTime fixtureClock;
        private static double ringingStarted;
        private static GameObject cameraRoot;
        private static RenderTexture target;

        //No -quit; this enters actual Play Mode and exits after verification.
        public static void RunFromCommandLine()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("Incoming UI smoke needs a graphics device; omit -nographics.");
            output=Path.GetFullPath("build/calling-date-ui/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            previousContentRoot=Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT");
            if(string.IsNullOrWhiteSpace(previousContentRoot))
            {
                var full=Path.GetFullPath("build/LovePlusContentFull/v1");
                Environment.SetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT",Directory.Exists(full)
                    ? full : Path.GetFullPath("build/LovePlusContent/v1"));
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
            boxCaptured=false;stage=0;callingSeen=false;callingNameOwnerChecked=false;callingConfessionReloadRequested=false;giftClicks=0;freeTimeClicks=0;invitationDone=false;invitationSelectors=0;expectedIncoming=17;dialogueLines=0;choiceClicks=0;ringingStarted=0;host=null;stopping=false;failure=null;runtimeError=null;
            callingTextBank=null;callingTextChecks=0;
            LoverMeetingMapSmokeTest.RunFromCommandLine();
            ActivityFramingSmokeTest.Verify();
            var boxProof = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText("tools/data/present_box_native.json"));
            foreach (var row in boxProof["cases"])
                Require(LovePlusPresentBoxRules.Selector((uint)row["option"] != 0, (byte)row["day"]) == (uint)row["selector"],
                    "Present-box selector differs from original native48.");
            outgoingMeeting = Environment.GetEnvironmentVariable("LOVEPLUS_CALLING_DATE_OUTGOING") == "1";
            var clock = Environment.GetEnvironmentVariable("LOVEPLUS_CALLING_DATE_CLOCK");
            fixtureClock = string.IsNullOrWhiteSpace(clock) ? DateTime.Today.AddHours(18).AddMinutes(37) :
                DateTime.Parse(clock, System.Globalization.CultureInfo.InvariantCulture);
            regularAppointmentDate = fixtureClock.Date.AddDays(14).AddHours(12);
            fixtureGirl = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_CALLING_DATE_GIRL"), out var girl) ? girl : 0;
            Require(fixtureGirl >= 0 && fixtureGirl < 3, "Invalid calling-date heroine fixture.");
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
                LovePlusScriptTextBankUiProbe.Flush(output);
                File.WriteAllText(Path.Combine(output,"report.json"),JsonConvert.SerializeObject(new
                { passed=failure==null,failure,fixtureGirl,fixtureClock,outgoingMeeting,mailId,dialogueLines,choiceClicks,invitationDone,invitationSelectors, callingSeen,giftClicks,freeTimeClicks,callingNameOwnerChecked,callingConfessionReloadRequested,boxCaptured,callingTextChecks, scope=(outgoingMeeting ? "Actual Home outgoing1 menu pointer and Map7" : "Actual incoming1 fixture ring, visible accept/now/Map7") + ", automatic task74, no debug exit, original VM, gift preview/confirmation, free-time Next pointer, return and disk reload; passive shared text identity checks; explicit relationship/ability and Editor-clock fixture, no natural courtship" },Formatting.Indented));
                Debug.Log((failure==null?"LOVEPLUS_CALLING_DATE_UI_OK: ":"LOVEPLUS_CALLING_DATE_UI_FAILED: "+failure)+output);
                EditorApplication.Exit(failure==null?0:1);
            }
        }

        private static void OnLog(string message,string stack,LogType type)
        {
            if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert ||
                message.StartsWith("LOVEPLUS_DIALOGUE_TOKEN_UNRESOLVED:", StringComparison.Ordinal) && message.Contains("デート場所"))
                runtimeError=message+"\n"+stack;
        }

        private static void Tick()
        {
            try
            {
                Require(runtimeError==null,"Runtime error: "+runtimeError);
                Require(EditorApplication.timeSinceStartup<deadline,"Calling-date UI timeout at "+stage);
                if(host==null)host=UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if(host==null||!Get<bool>("demoInitialized"))return;
                LovePlusScriptTextBankUiProbe.Observe(host,output);
                var session=Get<LovePlusPersistentSession>("persistentSession");
                //Normal reload may dispatch a Home RTC mail/monologue before
                //the incoming ring can be shown. Finish its actual VM first.
                if((stage>=1&&stage<=2||stage==3&&Get<LovePlusLoverInvitationTransaction>("loverInvitationTransaction")==null&&
                    Get<LovePlusLoverCallingDateSession>("callingDateSession")==null)&&Get<bool>("scenarioSessionActive"))
                {DriveScript();return;}
                if(stage==0)
                {
                    target=new RenderTexture(720,1592,24);
                    cameraRoot=new GameObject("Incoming UI Input Camera",typeof(Camera));
                    var camera=cameraRoot.GetComponent<Camera>();camera.enabled=false;camera.targetTexture=target;
                    camera.transform.position=new Vector3(0,0,-10);
                    var canvas=Get<Canvas>("canvas");canvas.renderMode=RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera=camera;canvas.planeDistance=1;
                    Call("StopOriginalScenario",true);
                    Set("loverEditorClock",(Func<DateTime>)(()=>fixtureClock));
                    session.StartNewGame();
                    session.Progression.OpeningProfile.SetRoomStyle(1);
                    session.StoryMode.BeginOpening();session.StoryMode.CompleteOpening();
                    session.Progression.FriendMode.Complete(fixtureGirl);
                    session.Progression.LoverMode.CompleteConfession(fixtureGirl,session.Progression.Relationship((uint)fixtureGirl),session.Progression.Calendar.OriginalDate);
                    session.StoryMode.CompleteFriendMode();
                    session.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag,1); LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(session.ScenarioState);
                    var scheduler=new LovePlusStoryModeSession(session.Progression,session.ScenarioState,session.StoryMode,LovePlusStoryModeDemoContent.Create())
                        {CurrentNativeTime=()=>fixtureClock};
                    scheduler.InitializeLoverHome(observedTime:fixtureClock,enterHome:false);
                    if (int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_CALLING_DATE_GIFT"), out var giftFixture))
                        session.Progression.LoverMode.Inventory.RecordPurchase(giftFixture, fixtureClock.Year,
                            fixtureClock.Month, Math.Max(1, fixtureClock.Day - 1));
                    if (outgoingMeeting)
                    {
                        var appointments = session.Progression.LoverMode.Appointments;
                        appointments.BeginDraft(0);
                        appointments.SelectDate(regularAppointmentDate);
                        appointments.SelectSpot(1);
                        appointments.CommitDraft(false);
                        session.Save();
                        session.SelectSavedPlayMode(true, fixtureClock);
                        session.SelectSavedPlayMode(false, fixtureClock);
                        Require(session.Progression.LoverMode.NativeMode == 2 && session.Progression.LoverMode.IsActive,
                            "Outgoing meeting fixture lost the selected normal mode2 bank.");
                    }
                    var doc=LovePlusSaveCodec.Capture(session.Progression,session.ScenarioState,session.Revision+1,DateTimeOffset.UtcNow,session.StoryMode);
                    doc.progression.profile_confession_date=DateTime.SpecifyKind(fixtureClock,DateTimeKind.Unspecified).ToString("O");
                    new LovePlusJsonSaveStore(Path.Combine(output,"saves")).Save(session.SlotName,doc);
                    Require(session.TryLoad(),"UI fixture save did not load");
                    Call("StartOrContinueStory",true,true);stage=1;return;
                }

                var home=Get<GameObject>("loverHomeRoot");
                var manager=LovePlusLoverTelephoneManagerSession.For(session.ScenarioState);
                if(stage==1)
                {
                    if(home==null||!home.activeInHierarchy)
                    {
                        var select=Get<GameObject>("saveSelectRoot");
                        if(!callingConfessionReloadRequested&&select?.activeInHierarchy==true)
                        {
                            var confirm=select.GetComponentsInChildren<Button>().Single(b=>b.name=="Confirm Selected Slot");
                            if(Pointer(confirm))callingConfessionReloadRequested=true;
                        }
                        else if(!callingConfessionReloadRequested && Get<GameObject>("titleRoot").activeInHierarchy)
                            Call("ShowSaveSelect");
                        else DriveScript();
                        return;
                    }
                    var now=fixtureClock;
                    Require(LovePlusLoverTelephoneRules.IsIncomingTimeAllowed(1,LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour)),"Incoming1 original time band is closed");
                    session.Progression.LoverMode.ApplyClockFeeling(240);
                    var abilities=new LovePlusPlayerAbilityState(session.ScenarioState);
                    for(var axis=0;axis<4;axis++)abilities.Set(axis,252);
                    if (outgoingMeeting)
                    {
                        if (!LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"), "Room Bar main_btn02")) return;
                        stage=2;return;
                    }
                    var record=new LovePlusLoverDateParentReturn(session.ScenarioState);
                    typeof(LovePlusLoverTelephoneManagerSession).GetMethod("BeginRinging",Private).Invoke(manager,new object[]{(byte)1,now,record});
                    Set("nextLoverIncomingUpdate",0f);stage=2;return;
                }
                if(stage==2)
                {
                    if (outgoingMeeting)
                    {
                        var telephone=Get<GameObject>("loverTelephoneRoot");
                        if (telephone?.activeInHierarchy!=true) return;
                        var rows = telephone.GetComponentsInChildren<Button>().Select(button => button.name).ToArray();
                        Require(rows.Contains("Telephone CancelDate") && rows.Contains("Telephone ChangeDate"),
                            "Existing ordinary appointment lost its telephone menu actions.");
                        Capture("outgoing-meeting-menu");
                        if (!Click(telephone, "Telephone InviteOut")) return;
                        Require(Get<LovePlusLoverInvitationTransaction>("loverInvitationTransaction")?.OutgoingType==1,
                            "Real menu click did not open outgoing1 VM.");
                        stage=3;return;
                    }
                    if(home?.activeInHierarchy!=true || !manager.IsRinging)return;
                    Require(manager.IncomingKind==1,"Meeting ring lost original type1");
                    Capture("incoming-meeting");
                    if(!LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"),"Room Bar main_btn02"))return;
                    stage=3;return;
                }
                if(Get<LovePlusMyroomMenuTransition>("roomMenuTransition").IsPlaying)return;
                var invitation=Get<LovePlusLoverInvitationTransaction>("loverInvitationTransaction");
                var calling=Get<LovePlusLoverCallingDateSession>("callingDateSession");
                if(invitation!=null)
                {
                    if(Get<ScenarioAsyncTicket>("loverInvitationSelectorTicket")!=null)
                    {
                        var rows=invitation.MeetingPlaces;
                        var selected=rows.FirstOrDefault(r=>r.Spot==12)??rows.First();
                        var control=LovePlusMyroomUiInput.AppointmentMapControl(Get<GameObject>("loverTownMapRoot"),selected.Area,selected.Spot);
                        if(control!=null&&Pointer(control)&&control.name=="Information Confirm")invitationSelectors++;
                    }
                    else DriveScript();
                    return;
                }
                if(!invitationDone)
                {
                    var record=session.Progression.LoverMode.Appointments.Record(2);
                    Require(record.IsActive && record.Spot>0,"Original invitation did not commit record2");
                    Require(record.Date.Value.Hour==0,"Immediate meeting unexpectedly gained scheduled hour");
                    invitationDone=true;
                }
                if(calling!=null)
                {
                    var vm=Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                    if(!callingNameOwnerChecked&&ReferenceEquals(vm?.GameState,calling.State)&&
                        Get<LovePlusLoverPlayerNameSession>("callingDateVoiceNames")!=null)
                    {
                        NativeNameVoiceSmokeTest.VerifyBoundSceneNameOwner(Get<UnityScenarioPresentationSink>("scenarioPresentation"),
                            calling.State,calling.Progression.LoverMode,calling.Profile);
                        callingNameOwnerChecked=true;
                    }
                    if(!callingNameOwnerChecked)return;
                    var textScope=Get<LovePlusLoverDateTextScope>("callingDateText");
                    var bank=Get<LovePlusScriptTextBank>("loverHomeScriptText");
                    Require(textScope!=null && textScope.UsesSharedNativeBank && !textScope.IsDisposed && bank!=null && !bank.IsRetired,
                        "Actual meeting did not borrow the live Home text owner.");
                    if(callingTextBank==null)callingTextBank=bank;
                    Require(ReferenceEquals(callingTextBank,bank),"Re-entered meeting replaced its Home text observations.");
                    callingTextChecks++;
                    Require(Get<GameObject>("callingDateExit") == null, "Debug return button leaked into the meeting story.");
                    var fashion = Get<LovePlusFashionPresentationController>("fashionPresentation");
                    if (!boxCaptured && fashion.CaptureState((uint)fixtureGirl).PresentBoxVisible &&
                        vm.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                    {
                        var external = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
                        if (external == null || external.IsAppearanceLoading ||
                            Get<LovePlusStartupSequenceController>("startupSequence").IsLoading) return;
                        var document = (LovePlusFashionDocument)typeof(LovePlusFashionPresentationController)
                            .GetField("database", Private).GetValue(fashion);
                        var itemState = fashion.CaptureItemVisualState((uint)fixtureGirl);
                        Require(itemState.PresentBoxSelector.HasValue, "Present-box selector is unavailable.");
                        Require(document.TryResolveItemVisual((uint)fixtureGirl,
                            itemState.PresentBoxSelector.Value, out var box), "Original present-box resource is unavailable.");
                        Require(external.ActiveFashionComponentIds.Contains(Path.ChangeExtension(box.model_component, null)),
                            "Visible present-box controller did not publish its original model.");
                        var camera = Get<Camera>("worldCamera");
                        var presenter = Get<LovePlusDialoguePresenter>("dialoguePresenter");
                        var collapse = (LovePlusDialogueWindowCollapseController)typeof(LovePlusDialoguePresenter)
                            .GetField("collapseController", Private).GetValue(presenter);
                        var pending = vm.PendingTicket;
                        if (!collapse.IsCollapsed && !Pointer((Button)typeof(LovePlusDialogueWindowCollapseController)
                                .GetField("collapseButton", Private).GetValue(collapse))) return;
                        Capture("calling-present-box", () =>
                        {
                            foreach (var draw in external.PublishedDrawOwners.Where(draw => draw.Models.Contains(Path.ChangeExtension(box.model_component, null))))
                            foreach (var renderer in draw.Renderers)
                            {
                                Require(renderer is SkinnedMeshRenderer, "Present-box posed geometry is unavailable.");
                                var mesh = new Mesh();
                                try
                                {
                                    ((SkinnedMeshRenderer)renderer).BakeMesh(mesh);
                                    var min = Vector2.one; var max = Vector2.zero;
                                    foreach (var vertex in mesh.vertices)
                                    {
                                        var point = camera.WorldToViewportPoint(renderer.localToWorldMatrix.MultiplyPoint3x4(vertex));
                                        min = Vector2.Min(min, point); max = Vector2.Max(max, point);
                                        Require(point.z > 0 && point.x >= 0 && point.x <= 1 && point.y >= 0 && point.y <= 1,
                                            "Posed present box is outside the actual phone viewport: " + point);
                                    }
                                    Debug.Log("LOVEPLUS_PRESENT_BOX_POSED: min=" + min + ", max=" + max +
                                        ", aspect=" + camera.aspect + ", fov=" + camera.fieldOfView);
                                }
                                finally { UnityEngine.Object.DestroyImmediate(mesh); }
                            }
                        });
                        Require(ReferenceEquals(pending, vm.PendingTicket), "Gift inspection advanced the original dialogue.");
                        Require(Pointer((Button)typeof(LovePlusDialogueWindowCollapseController)
                            .GetField("restoreButton", Private).GetValue(collapse)), "Could not restore the original dialogue window.");
                        boxCaptured = true;
                    }
                    if(!callingSeen){callingSeen=true;Capture("calling-start");}
                    var gift=Get<GameObject>("callingDateGiftPanel");
                    if(gift!=null&&gift.activeInHierarchy)
                    {
                        Capture("calling-gift-selection");
                        var preview = gift.GetComponent<LovePlusInventoryPanelUi>();
                        if (preview.HasDetail)
                        {
                            var picture = gift.GetComponentsInChildren<RawImage>(true).Single(image => image.name == "Detail Picture");
                            if (picture.texture == null) return;
                            var confirm = gift.GetComponentsInChildren<Button>().Single(button => button.name == "Gift Detail Confirm");
                            Require(confirm is LovePlusTexturedButton, "Gift confirmation is not the shared arced button.");
                            Capture("calling-gift-preview");
                            if (Pointer(confirm)) giftClicks++;
                            return;
                        }
                        var candidates=calling.GiftCandidates();
                        Require(candidates.Count>0,"Original968 did not supply its owned gift candidate/autopurchase464.");
                        var item=gift.GetComponentsInChildren<Button>().FirstOrDefault(button=>button.name=="Calling Date Gift "+candidates[0]);
                        Require(item is LovePlusOptionMenuItem option && option.Label.alignment == TextAnchor.MiddleCenter,
                            "Gift item did not use the shared centered option row.");
                        Require(!gift.GetComponentsInChildren<Button>().Single(button => button.name == "Gift Confirm").interactable,
                            "Unselected gift could be confirmed.");
                        Require(giftClicks<2,"Gift selection unexpectedly returned to the original prompt.");
                        Pointer(item); return;
                    }
                    var panel=Get<LovePlusLoverFreeTimePanel>("callingDatePanel");
                    if(panel?.Root!=null&&panel.Root.activeInHierarchy)
                    {
                        Require(panel.Root.transform.Find("Free Time Menu") == null && panel.Root.transform.Find("Free Time Background") == null,
                            "Meeting free time still displays the placeholder sheet or a full-screen continue target.");
                        var next=panel.Root.GetComponentsInChildren<Button>().Single(button=>button.name=="Free Time Next");
                        Require(next is LovePlusTexturedButton, "Next did not use the shared arced button.");
                        Capture("calling-free-time");
                        if(Pointer(next))freeTimeClicks++;
                        return;
                    }
                    DriveScript();return;
                }
                if(!callingSeen)
                {
                    if(home==null||!home.activeInHierarchy)return;
                    Require(Get<bool>("scenarioSessionActive") || Get<LovePlusStartupSequenceController>("startupSequence").IsLoading,
                        "Original immediate appointment did not automatically dispatch; Home status="+Get<Text>("loverHomeStatus")?.text);
                    return;
                }
                if(home==null||!home.activeInHierarchy)return;
                Require(dialogueLines>0&&choiceClicks>0&&invitationSelectors>0,"Original UI interaction was not exercised");
                Require(giftClicks>0 && boxCaptured && freeTimeClicks>0,"Gift preview, box or Next input did not complete");
                Require(Get<IDisposable>("presentBoxFraming") == null, "Completed meeting retained the gift framing lease.");
                Require(callingNameOwnerChecked&&Get<UnityScenarioPresentationSink>("scenarioPresentation").SpecialVoiceResolver==null,
                    "Calling name owner was not bound to the transaction or survived return.");
                Require(callingTextChecks>1 && !callingTextBank.IsRetired && Get<LovePlusLoverDateTextScope>("callingDateText")==null &&
                    ReferenceEquals(callingTextBank,Get<LovePlusScriptTextBank>("loverHomeScriptText")),
                    "Completed meeting discarded Home observations or retained its activity binding.");
                var disk=new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(output,"saves")),session.SlotName);
                Require(disk.TryLoad(),"Calling-date completion did not save");
                Require(disk.Progression.LoverMode.Appointments.Record(2).Status==6,"Original task74 return did not persist");
                var ordinaryDate = disk.Progression.LoverMode.Appointments.Record(0);
                if (outgoingMeeting)
                    Require(ordinaryDate.Date == regularAppointmentDate && ordinaryDate.Status == 1 && ordinaryDate.Spot == 1,
                        "Outgoing meeting changed the existing ordinary appointment.");
                else Require(!ordinaryDate.IsActive,"Calling-date fabricated ordinary date");
                var statistics=new LovePlusLoverStatisticsState(disk.ScenarioState);
                Require(statistics.TryReadCallingDateFeeling(out _),"Original return feeling did not persist");
                Capture("calling-return");Finish();
            }
            catch(Exception error){failure=error.ToString();Finish();}
        }

        private static void DriveScript()
        {
            var runtime=Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            Require(runtime?.Status!=ScenarioRuntimeStatus.Faulted,"Calling VM failed: "+runtime?.Error);
            if(runtime?.PendingTicket?.Kind==ScenarioTicketKind.Dialogue)
            { dialogueLines++;Call("OnScenarioAdvance"); }
            else if(runtime?.PendingTicket?.Kind==ScenarioTicketKind.Choice)
            {
                Debug.Log("LOVEPLUS_CALLING_CHOICE_PROBE: object=" + runtime.CurrentScenarioObject?.index +
                    ", block=" + runtime.CurrentBlockLabel + ", labels=" + string.Join(" | ",
                        Get<Canvas>("canvas").GetComponentsInChildren<Button>().Where(button => button.name.StartsWith("Scenario Choice "))
                            .SelectMany(button => button.GetComponentsInChildren<Text>()).Select(label => label.text)));
                var labels = Get<Canvas>("canvas").GetComponentsInChildren<Button>()
                    .Where(button => button.name.StartsWith("Scenario Choice ")).SelectMany(button => button.GetComponentsInChildren<Text>());
                Require(labels.All(label => !label.text.Contains("▲生成")), "Generated recipe labels remained placeholders.");
                var choice=Get<Canvas>("canvas").GetComponentsInChildren<Button>().FirstOrDefault(b=>b.name=="Scenario Choice 1"&&b.gameObject.activeInHierarchy);
                if(choice!=null&&Pointer(choice))choiceClicks++;
            }
        }

        private static bool Click(GameObject root,string label)
        {
            Require(root!=null && root.activeInHierarchy,"Expected visible panel for "+label+
                "; scenario="+Get<bool>("scenarioSessionActive"));
            //CreateSizedTextButton keeps Label beside its transparent Button,
            //inside the named parent. Match the real active hit target.
            var buttons=root.GetComponentsInChildren<Button>();
            var matches=buttons.Where(button=>button.name==label || button.transform.parent.name==label || label=="返回" && button.name=="Back Button").ToArray();
            Require(matches.Length==1,"Expected one visible "+label+"; actual="+
                string.Join(",",buttons.Select(b=>b.transform.parent.name+":"+b.IsInteractable())));
            return Pointer(matches[0]);
        }
        private static bool Pointer(Button button)
        {
            if(!button.IsInteractable())return false;
            Canvas.ForceUpdateCanvases();var rect=(RectTransform)button.transform;
            var pointer=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left,
                position=RectTransformUtility.WorldToScreenPoint(Get<Canvas>("canvas").worldCamera,rect.TransformPoint(rect.rect.center))};
            var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(pointer,hits);
            if(hits.Count==0||hits[0].gameObject.GetComponentInParent<Button>()!=button)
            {
                Debug.Log("LOVEPLUS_CALLING_POINTER_BLOCKED: button=" + button.name + ", hit=" +
                    (hits.Count == 0 ? "none" : hits[0].gameObject.name) + ", position=" + pointer.position);
                return false;
            }
            pointer.pointerCurrentRaycast=hits[0];ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerClickHandler);return true;
        }
        private static void Capture(string name, Action verify = null)
        {
            foreach (var height in new[] {1280,1592})
                LovePlusScenarioCapture.Capture(host, output, name + "-" + height, 720, height, inspect: _ => verify?.Invoke());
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
