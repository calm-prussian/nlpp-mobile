using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LplusHomeSessionSmokeTest
    {
        private sealed class Pending : LovePlusLplusHomeSession.IDialog
        { public bool Complete { get; set; } public int Result { get; set; } }
        private sealed class Host : LovePlusLplusHomeSession.IHost, LovePlusLplusHomeSession.ISettingsHost, LovePlusLplusHomeSession.IObjectInterruptHost
        {
            public Pending Pending;
            public ulong NextObjectToken;
            public int Releases, Voices, Objects, Greetings, StoppedObjects;
            public readonly List<int> Guides = new List<int>();
            private Pending New() => Pending = new Pending();
            public LovePlusLplusHomeSession.IWait Initialize(LovePlusLplusHomeSession.Context context) => New();
            public LovePlusLplusHomeSession.IWait PrepareAppearance(LovePlusLplusHomeSession.Context context) => New();
            public LovePlusLplusHomeSession.IWait Fade(bool show) => New();
            public LovePlusLplusHomeSession.IDialog ShowGuide(int id, int kind) { Guides.Add(id); return New(); }
            public LovePlusLplusHomeSession.IWait ShowPendingNotifications(LovePlusLplusHomeSession.Context context) => New();
            public ulong SelectObjectScript(LovePlusLplusHomeSession.Context context) { Objects++; return NextObjectToken; }
            public LovePlusLplusHomeSession.IWait Play(LovePlusLplusHomeSession.Context context, LovePlusLplusHomeSession.Playback content)
            { if (context.Mode == 3) Greetings++; else if (content.ScriptToken == 0) Voices++; return New(); }
            public LovePlusLplusHomeSession.IWait ShowSettings(LovePlusLplusSettings settings) => New();
            public void StopObjectScript(LovePlusLplusHomeSession.Context context) { StoppedObjects++; }
            public void Release(LovePlusLplusHomeSession.Context context) { Releases++; }
        }
        public static void RunFromCommandLine()
        {
            var state = new ScenarioGameState(); LovePlusLplusHomeSession.InitializeNewSave(state);
            var now = new DateTime(2026, 10, 25, 12, 0, 0); var host = new Host();
            var session = Create(state, host, () => now);
            session.Tick(0); session.Tick(100);
            Require(session.NativeState == 0 && !session.RequestExit(), "Initialization wait was bypassed");
            PumpToIdle(session, host);
            Require(host.Guides.SequenceEqual(new[] { 1,2,3,4,5,6 }) && session.GuideRead && host.Greetings == 0,
                "First-entry original guide/greeting gate");
            Require(session.RequestSettings() && session.NativeState==17, "Independent settings modal did not enter state17");
            session.Tick(100); Require(session.NativeState==17 && !session.RequestExit() && !session.RequestSettings(), "Settings pending boundary was bypassed");
            host.Pending.Complete=true;session.Tick(0);Require(session.CanExit,"Settings dismissal did not restore idle");
            session.Tick(30); Require(host.Objects == 0 && host.Voices == 0, "Idle fired before strict original30second boundary");
            session.Tick(.01); session.Tick(0);
            Require(host.Objects == 1 && host.Voices == 1, "Actual object priority/random idle boundary");
            session.Tick(100); Require(session.NativeState == 10, "Audio wait advanced without completion");
            host.Pending.Complete = true; session.Tick(0);
            // Native 0x4a797c..0x4a7b70: UI state 1 Pos_LPM_Btn_MOD interrupts state 11 after white fade-out.
            host.NextObjectToken = 0x0103ba0007000000UL;
            session.Tick(31);
            for (var i = 0; i < 10 && session.NativeState != 11; i++)
            {
                if (host.Pending != null) host.Pending.Complete = true;
                session.Tick(0);
            }
            session.Tick(0);
            Require(session.NativeState == 11 && session.CanInterruptObject && !session.CanExit,
                "State 11 object script did not expose UI state 1 interrupt.");
            var scriptWait = host.Pending;
            Require(session.RequestInterruptObject() && !session.CanInterruptObject && host.StoppedObjects == 0 &&
                !ReferenceEquals(host.Pending, scriptWait),
                "State 11 interrupt did not begin white fade-out before stopping VM.");
            session.Tick(100);
            Require(session.NativeState == 11 && host.StoppedObjects == 0,
                "State 11 stopped object VM before fade-out finished.");
            host.Pending.Complete = true;
            session.Tick(0);
            Require(host.StoppedObjects == 1 && session.NativeState == 6,
                "State 11 interrupt did not stop object VM and enter state 6 after fade-out.");
            host.NextObjectToken = 0;
            PumpToIdle(session, host);
            Require(session.RequestExit(), "Idle exit unavailable");
            for (var i=0; i<10 && !session.Complete; i++) { if(host.Pending!=null) host.Pending.Complete=true; session.Tick(0); }
            Require(session.Complete && host.Releases == 1, "Original exit release boundary");
            session.Dispose(); Require(host.Releases == 1, "Duplicate owner release");
            //Cancellation of the original guide is result2, and still sets bit0.
            state = new ScenarioGameState(); LovePlusLplusHomeSession.InitializeNewSave(state); host = new Host();
            session = Create(state, host, () => now);
            for (var i=0; i<80 && host.Guides.Count==0; i++) { if(host.Pending!=null)host.Pending.Complete=true;session.Tick(0); }
            host.Pending.Result=2; PumpToIdle(session,host);
            Require(host.Guides.Count==1 && session.GuideRead,"Original guide cancel did not close/set read flag");
            session.Dispose();
            Require(LovePlusLplusHomeSession.GreetingPeriod(now.Date.AddHours(4))==0 &&
                LovePlusLplusHomeSession.GreetingPeriod(now.Date.AddHours(5))==1 &&
                LovePlusLplusHomeSession.GreetingPeriod(now.Date.AddHours(21))==6,"Original greeting period table");
            Debug.Log("LOVEPLUS_LPLUS_HOME_SESSION_OK: independent lifecycle and genuine pending-boundary contracts");
        }
        private static LovePlusLplusHomeSession Create(ScenarioGameState state, Host host, Func<DateTime> clock) =>
            new LovePlusLplusHomeSession(0,state,host,clock,at=>new LovePlusLplusTimetable(0,at,3,t=>0),
                context=>Array.Empty<ushort>(),max=>0,value=>{},()=> (0u,(short)255));
        private static void PumpToIdle(LovePlusLplusHomeSession session,Host host)
        {
            for(var i=0;i<80&&!session.CanExit;i++){if(host.Pending!=null)host.Pending.Complete=true;session.Tick(0);}
            Require(session.CanExit,"Lifecycle did not reach idle");
        }
        private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    }
}
