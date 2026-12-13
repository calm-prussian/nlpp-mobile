using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTelephoneTextSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static int checks;
        public static void RunFromCommandLine()
        {
            checks = 0;
            for (var girl = 0; girl < 3; girl++)
                for (var kind = 0; kind < 6; kind++) Verify(girl, kind);
            Debug.Log("LOVEPLUS_TELEPHONE_TEXT_OK checks=" + checks + " girls=3 kinds=6 actual-host-init/native762/shared-bank/rebind/page-close/retirement/unknown/source-isolation");
        }

        private static void Verify(int girl, int kind)
        {
            var root = new GameObject("Telephone text component"); root.SetActive(false);
            var folder = Path.Combine(Path.GetTempPath(), "telephone-text-" + Guid.NewGuid().ToString("N"));
            try
            {
                var host = root.AddComponent<LovePlusDemoBootstrap>();
                var sink = root.AddComponent<UnityScenarioPresentationSink>();
                var driver = root.AddComponent<ScenarioRuntimeDriver>();
                var now = new DateTime(2012, 4, 15, 12, 0, 0);
                var live = new LovePlusPersistentSession(new LovePlusJsonSaveStore(folder), localNowProvider: () => now);
                var lover = live.Progression.LoverMode;
                lover.CompleteConfession(girl, live.Progression.Relationship((uint)girl), live.Progression.Calendar.OriginalDate);
                lover.Appointments.BeginDraft(0); lover.Appointments.SelectDate(now.AddDays(7));
                lover.Appointments.SelectSpot(201); lover.Appointments.CommitDraft(false);
                Set(host, "persistentSession", live); Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "loverTelephoneDate", now);
                var mode = Enum.Parse(typeof(LovePlusDemoBootstrap).GetNestedType("DemoPlayMode", BindingFlags.NonPublic), "LoverTelephone");
                Set(host, "activePlayMode", mode);
                var text = LovePlusFriendMailTextCatalog.LoadFromResources();
                Set(host, "dialogueTextResolver", Resolver());
                var original = (LovePlusLoverDateTextScope)Invoke(host, "CreateLoverHomeTextScope");
                var bank = (LovePlusScriptTextBank)Get(host, "loverHomeScriptText");
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverFoodTextCommands.Configure(commands, original.SetNativeSlot, text);
                Execute(new ScenarioRuntime(live.ScenarioState, commands), Call(762, 23, 24));
                original.SetNativeSlot(5, "explicit observed proposal"); original.SetNativeSlot(43, string.Empty);
                original.Dispose();

                ScenarioGameState Attach()
                {
                    Set(host,"loverTelephoneTransaction",null); Set(host,"loverInvitationTransaction",null);
                    Set(host,"loverCancellationTransaction",null); Set(host,"loverIncomingTelephoneTransaction",null);
                    if(kind==0)
                    {
                        var owner=new LovePlusLoverTelephoneTransaction(live.ScenarioState,lover,now,false);
                        Set(host,"loverTelephoneTransaction",owner); return owner.State;
                    }
                    if(kind==1||kind==2||kind==5)
                    {
                        if(kind==5)LovePlusLoverTelephoneManagerSession.For(live.ScenarioState).ApplyReturnedManager(
                            new LovePlusLoverDateParentReturn.TelephoneManager { state_44=2,incoming_47=2,
                                clock=LovePlusLoverTelephoneManagerSession.NativeClock(now) });
                        var owner=new LovePlusLoverInvitationTransaction(live.ScenarioState,live.Progression,now,
                            (_,__)=>false,_=>true,reschedule:kind==2,incomingKind:kind==5?(byte)2:(byte)0);
                        //Explicit draft input for this text/callback component.
                        owner.Appointments.SelectDate(now.AddDays(7));owner.Appointments.SelectSpot(201);
                        Set(host,"loverInvitationTransaction",owner);return owner.State;
                    }
                    if(kind==3)
                    {
                        var owner=new LovePlusLoverCancellationTransaction(live.ScenarioState,live.Progression,now,false);
                        Set(host,"loverCancellationTransaction",owner);return owner.State;
                    }
                    LovePlusLoverTelephoneManagerSession.For(live.ScenarioState).ApplyReturnedManager(
                        new LovePlusLoverDateParentReturn.TelephoneManager { state_44=2,incoming_47=17,
                            clock=LovePlusLoverTelephoneManagerSession.NativeClock(now) });
                    var incoming=new LovePlusLoverIncomingTelephoneTransaction(live.ScenarioState,lover,now);
                    Set(host,"loverIncomingTelephoneTransaction",incoming);return incoming.State;
                }
                Action<NativeCommandContext,ScenarioCommandResult> oldObserver=null;
                NativeCommandContext oldContext=null;
                for(var entry=0;entry<2;entry++)
                {
                    var state=Attach();
                    var liveBefore=Fingerprint(live);var transactionBefore=JsonConvert.SerializeObject(state.CaptureSnapshot());
                    Invoke(host,"PrepareLoverHomeTextScene",mode);
                    Need(ReferenceEquals(bank,Get(host,"loverHomeScriptText"))&&!bank.IsRetired,
                        "Telephone discarded the observed Home text owner.");
                    commands=LovePlusNativeCommands.CreateDefault(null);driver.Initialize(state,commands);
                    Invoke(host,"ConfigureLoverTelephoneRuntime",commands);
                    var scope=(LovePlusLoverDateTextScope)Get(host,"loverTelephoneText");
                    var observer=(Action<NativeCommandContext,ScenarioCommandResult>)Get(host,"loverTelephoneTextObserver");
                    if(observer!=null)
                    {
                        var context=(NativeCommandContext)Activator.CreateInstance(typeof(NativeCommandContext),Private,
                            null,new object[]{driver.Runtime,Call(120),Array.Empty<uint>()},null);
                        if(oldObserver!=null)
                        {
                            scope.SetNativeSlot(10,"next process sentinel");oldObserver(oldContext,ScenarioCommandResult.Completed());
                            Need(bank.TryRead(10,out var retained)&&retained=="next process sentinel",
                                "Old invitation callback updated the next process text.");
                        }
                        observer(context,ScenarioCommandResult.Completed());
                        Need(bank.TryRead(10,out var month)&&month==text.Resolve(0x103,now.AddDays(7).Month-1),
                            "Current invitation callback lost its actual selected date.");
                        oldObserver=observer;oldContext=context;
                    }
                    Need(scope.UsesSharedNativeBank && !scope.IsDisposed,"Actual telephone initializer did not borrow Home text.");
                    var hasMenu=bank.TryRead(24,out var menu);
                    Need(bank.TryRead(5,out var proposal)&&proposal=="explicit observed proposal"&&hasMenu&&
                        menu==text.Resolve(0x6300,23)&&bank.TryRead(43,out var empty)&&empty==string.Empty,
                        "Actual telephone name/clock initialization cleared untouched shared slots.");
                    var previous=(LovePlusDialogueTextResolver)Get(host,"dialogueTextResolver");
                    var next=Resolver();scope.Rebind(next);
                    Need(!previous.Resolve(text.Resolve(0x200,24),false).IsFullyResolved&&
                        next.Resolve(text.Resolve(0x200,24),false).Text==menu&&next.Resolve(text.Resolve(0x200,43),false).IsFullyResolved&&
                        next.Resolve(text.Resolve(0x200,43),false).Text==text.Resolve(0x200,43),"Rebind lost values/empty or retained the old resolver.");
                    Invoke(host,"StopLoverTelephoneUi");
                    Need(!scope.IsDisposed && sink.SpecialVoiceResolver!=null,"Closing a telephone subpage retired its active script bindings.");
                    var stale=(Action<int,string>)scope.SetNativeSlot;
                    Invoke(host,"DisposeLoverTelephoneScriptBindings");
                    var listeners=(Delegate)typeof(ScenarioRuntime).GetField("NativeCommandExecuted",Private).GetValue(driver.Runtime);
                    Need(observer==null||listeners==null||!listeners.GetInvocationList().Contains(observer),
                        "Disposed invitation retained its old text observer.");
                    Need(scope.IsDisposed&&!bank.IsRetired&&sink.SpecialVoiceResolver==null,"Telephone end leaked bindings or retired Home text.");
                    Reject(()=>stale(24,"late result"));
                    Need(liveBefore==Fingerprint(live)&&transactionBefore==JsonConvert.SerializeObject(state.CaptureSnapshot()),
                        "Text setup/disposal changed the actual live/transaction state or RNG.");
                }
                Invoke(host,"ForgetLoverHomeScriptText");
                Need(bank.IsRetired,"Changing Home retained telephone observations.");
                Set(host,"dialogueTextResolver",Resolver());
                using(var fresh=(LovePlusLoverDateTextScope)Invoke(host,"CreateLoverHomeTextScope"))
                {
                    bank=(LovePlusScriptTextBank)Get(host,"loverHomeScriptText");
                    Need(!bank.TryRead(5,out _)&&!bank.TryRead(24,out _)&&!bank.TryRead(43,out _),"Another Home inherited telephone text.");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                if(Directory.Exists(folder))Directory.Delete(folder,true);
            }
        }
        private static LovePlusDialogueTextResolver Resolver()=>new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo());
        private static string Fingerprint(LovePlusPersistentSession value)=>JsonConvert.SerializeObject(
            LovePlusSaveCodec.Capture(value.Progression,value.ScenarioState,value.Revision,DateTimeOffset.UnixEpoch,value.StoryMode));
        private static object Get(object host,string name)=>host.GetType().GetField(name,Private).GetValue(host);
        private static void Set(object host,string name,object value)=>host.GetType().GetField(name,Private).SetValue(host,value);
        private static object Invoke(object host,string name,params object[] args)=>host.GetType().GetMethod(name,Private).Invoke(host,args);
        private static void Need(bool value,string message){checks++;if(!value)throw new InvalidOperationException(message);}
        private static void Reject(Action action)
        {try{action();}catch(ObjectDisposedException){checks++;return;}throw new InvalidOperationException("A retired telephone callback executed.");}
    }
}
