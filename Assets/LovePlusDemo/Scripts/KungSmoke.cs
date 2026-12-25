#if UNITY_EDITOR
using System;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Bee
{
    public sealed partial class TwinHost
    {
        public static void RunKungSmoke()
        {
            KungSmoke.RunRules();
            var state=new ScenarioGameState();
            var items=new LovePlusLoverSpecialItemState(state);
            items.InitializeNewSave();
            if(LovePlusLoverMiniGameMenu.Read(state,out _).Contains(2)) throw new Exception("Premature unlock");
            items.Acquire(0x93);
            if(!LovePlusLoverMiniGameMenu.Read(state,out _).Contains(2)) throw new Exception("No menu entry");
            string path=Environment.GetEnvironmentVariable("KUNG_TEST_ROOT");
            if(string.IsNullOrEmpty(path)) throw new Exception("Set KUNG_TEST_ROOT to the private content root");
            var mount=LovePlusResources.Mount(path);
            while(mount.MoveNext()) {}
            var host=new GameObject("Kung Fu smoke").AddComponent<TwinHost>();
            try
            {
                host.LoadKung();
                if(host.error!=null) throw new Exception(host.error);
                if(host.kungImages.Count!=211) throw new Exception("Incomplete image set");
                for(int stage=1;stage<=12;stage++)
                {
                    var game=KungSmoke.Ready(stage);
                    for(int i=0;i<240;i++)
                    {
                        game.Step(default);
                        foreach(var enemy in game.Enemies)
                            if(!host.kungImages.ContainsKey((game.Stage+140)*1000+enemy.Pose))
                                throw new Exception("Missing enemy pose");
                    }
                }
                foreach(int g in new[]{0,1,2})
                {
                    var bank=new TwinTalk(LovePlusResources.ActiveRomDirectoryPath,g);
                    foreach(int selector in new[]{41,42,43,44,45,251,261,262,263,271,272,273,281,282,283,291,292,293})
                        if(bank.Get(selector)?.Voice==null || bank.Get(selector).Voice==0) throw new Exception("Selector "+selector);
                }
                var sequences=System.IO.Path.Combine(LovePlusResources.ActiveRomDirectoryPath,"audio/portable/sequences");
                var files=System.IO.Directory.GetFiles(System.IO.Path.Combine(sequences,"LP2_CTR"),"*BGM_MG3_*.ogg")
                    .Concat(System.IO.Directory.GetFiles(System.IO.Path.Combine(sequences,"LP2_CTR_MG3_YieAr"),"*SAR_*_MG3_*.ogg")).ToArray();
                if(files.Length<34) throw new Exception("Incomplete MG3 sound bank");
                foreach(var file in files) LovePlusVorbisDecoder.DecodeToPcm(System.IO.File.ReadAllBytes(file));
                Debug.Log("KUNG_SMOKE_OK images="+host.kungImages.Count+" audio="+files.Length);
            }
            finally { DestroyImmediate(host.gameObject); }
            if(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TWIN_TEST_PACK"))) TwinFlightSmoke.Run();
        }
    }
}
#endif

#if UNITY_EDITOR || KUNG_TEST
namespace LovePlus.Demo.Bee
{
    internal static class KungSmoke
    {
        static void Check(bool ok,string message)
        {
            if(!ok) throw new System.InvalidOperationException(message);
        }

        internal static KungMatch Ready(int stage=1,int girl=-1,bool protect=true)
        {
            var match=new KungMatch(stage,girl,protect,23);
            for(int i=0;i<30;i++) match.Step(default);
            Check(match.State==KungMatch.Phase.Fight,"Intro");
            return match;
        }

        internal static void RunRules()
        {
            int[] x={0,1,1,1,0,-1,-1,-1}, y={-1,-1,0,1,1,1,0,-1};
            for(int i=0;i<8;i++)
            {
                Check(KungMatch.Direction(x[i],y[i],1)==i+1,"Octant");
                Check(KungMatch.Direction(-x[i],y[i],-1)==i+1,"Mirror");
                for(int b=0;b<2;b++)
                {
                    var m=Ready();
                    m.Step(new TwinFlight.Pad{X=x[i],Y=y[i],Shoot=b==0,Bomb=b==1});
                    Check(m.Player.Active>0 && m.Player.Pose>=7 && m.Player.Pose<28,"Attack");
                    for(int j=0;j<13;j++) m.Step(default);
                    Check(m.Player.Active==0 && m.Player.Lift==0,"Recovery");
                }
            }
            var jump=Ready();
            jump.Step(new TwinFlight.Pad{Y=-1});
            for(int i=0;i<3;i++) jump.Step(new TwinFlight.Pad{Y=-1,Shoot=true});
            Check(jump.Player.Lift==52 && jump.Player.Active==0,"No late jump attack");
            foreach(int facing in new[]{-1,1})
            foreach(bool punch in new[]{true,false})
            {
                var m=Ready();
                m.Player.X=120;
                m.Enemies[0].X=120+facing*64;
                var pad=new TwinFlight.Pad{Shoot=punch,Bomb=!punch};
                m.Step(pad);
                Check(m.Player.Active==3 && m.Player.Pose==(punch?19:10) &&
                    m.Player.X==120+12*facing,"Neutral button faces rival");
                for(int i=0;i<5;i++) m.Step(pad);
                Check(m.Player.Active==0 && m.Player.X==120,"No auto-repeat or drift");
                pad.Y=1;
                m.Step(pad);
                Check(m.Player.Pose==(punch?21:12),"Held button and fresh direction");
                for(int i=0;i<3;i++) m.Step(pad);
                pad.Y=0;
                m.Step(pad);
                Check(m.Player.Active==0,"Centring does not attack");
                m.Step(default);
                m.Step(pad);
                Check(m.Player.Active==3 && m.Player.Pose==(punch?19:10),"Second tap");
            }
            Check(KungMatch.NextStage(10,199999,false)==11 && KungMatch.NextStage(10,200000,false)==11 &&
                !KungMatch.CanTriggerSyaorinIntrusion(11,199999,false) &&
                KungMatch.CanTriggerSyaorinIntrusion(11,200000,false) &&
                !KungMatch.CanTriggerSyaorinIntrusion(11,250000,true),"Syaorin Stage 11 intrusion gating");

            var ambush=new KungMatch(11,-1,true,23,initialScore:200000);
            Check(ambush.State==KungMatch.Phase.Intrusion && ambush.AmbushSyaorin!=null,"Syaorin ambush cutscene starts on Stage 11");
            bool sawFlash=false, sawArc=false;
            for(int i=0;i<18;i++)
            {
                ambush.Step(default);
                if(ambush.IntrusionFlash>0) sawFlash=true;
                if(ambush.AmbushSyaorin!=null && ambush.AmbushSyaorin.Lift>0) sawArc=true;
            }
            Check(sawFlash && sawArc && ambush.Stage==12 && ambush.State==KungMatch.Phase.Ready && ambush.AmbushSyaorin==null,
                "Syaorin ambush arc + flash advances to Stage 12");
            for(int i=0;i<30;i++) ambush.Step(default);
            for(int i=0;i<1500 && ambush.State==KungMatch.Phase.Fight;i++)
            {
                int dx=ambush.Enemies[0].X-ambush.Player.X;
                ambush.Step(new TwinFlight.Pad{X=dx>=0?1:-1,Shoot=System.Math.Abs(dx)<41 && i%2==0});
            }
            for(int i=0;i<36;i++) ambush.Step(default);
            Check(ambush.State==KungMatch.Phase.Won && ambush.SyaorinDefeated,"Syaorin defeat flag recorded");
            int loop1Score=ambush.Score;
            ambush.StartNextLoop();
            Check(ambush.LoopCount==1 && ambush.Stage==1 && ambush.State==KungMatch.Phase.Ready && ambush.Score==loop1Score,
                "Kung-Fu Loop 2+ retains score and restarts at Stage 1");

            var doubleBonus=Ready(3);
            doubleBonus.ScoreShift=2;
            for(int i=0;i<1500 && doubleBonus.State==KungMatch.Phase.Fight;i++)
            {
                int dx=doubleBonus.Enemies[0].X-doubleBonus.Player.X;
                doubleBonus.Step(new TwinFlight.Pad{X=dx>=0?1:-1,Shoot=System.Math.Abs(dx)<41 && i%2==0});
            }
            int preScore=doubleBonus.Score;
            for(int i=0;i<36;i++) doubleBonus.Step(default);
            Check(doubleBonus.Score-preScore==8*2400+((3*5000)<<2),"2x Miracle scoreShift Perfect bonus");

            var comp=new MgCompanionState(1,3,42);
            Check(comp.Stress==0,"Initial stress 0");
            comp.ApplyQnaDelta(-1,161);
            Check(comp.Stress==10,"Q&A timeout +10 stress");
            comp.ApplyQnaDelta(0,141);
            Check(comp.Stress==5,"Q&A best answer -5 stress");
            comp.ApplyQnaDelta(0,141);
            comp.ApplyQnaDelta(0,141);
            Check(comp.Stress==0,"Stress clamps to 0");
            int chant=comp.TryStartMiracle(1);
            Check(chant>=111 && chant<=115 && comp.Chanting && !comp.CanTriggerMiracle(1),"One-shot Miracle chant");
            Check(comp.StepTimers(150,out int mSlot,out bool isPrank,out int execSel) && mSlot==1 && !isPrank && execSel>=121 && execSel<=126,
                "0-stress Miracle resolves beneficial");
            comp.TriggerBlackout();
            Check(comp.IsBlackoutCovered,"Blackout active");
            comp.StepTimers(220,out _,out _,out _); // 20 ticks left -> flicker open window (18..21)
            Check(!comp.IsBlackoutCovered,"Blackout flickers open at 20 ticks");
            comp.StepTimers(5,out _,out _,out _); // 15 ticks left -> covered again
            Check(comp.IsBlackoutCovered,"Blackout closes after first flicker");

            for(int stage=1;stage<=12;stage++)
            {
                var m=Ready(stage);
                for(int i=0;i<1500 && m.State==KungMatch.Phase.Fight;i++)
                {
                    int dx=m.Enemies[0].X-m.Player.X;
                    m.Step(new TwinFlight.Pad{X=dx>=0?1:-1,Shoot=System.Math.Abs(dx)<41 && i%2==0});
                }
                Check(m.Rival==0 && m.Health==8,"Protected battle "+stage);
                int score=m.Score;
                for(int i=0;i<36;i++) m.Step(default);
                Check(m.Score-score==8*2400+stage*10000,"Perfect bonus");
                Check(stage<11?m.Stage==stage+1:m.State==KungMatch.Phase.Won,"Progress");
            }
            for(int g=0;g<3;g++)
            {
                var m=Ready(1,g);
                // FUN_004f0f70: initial cool = 225 steps (15.0s @ 15 Hz); combat continues in real time during ChangeTicks!
                for(int i=0;i<225;i++) m.Step(default);
                for(int i=0;i<160 && !m.IsHandoffCountingDown;i++) m.Step(default);
                Check(m.IsHandoffCountingDown && !m.Assisted && m.State==KungMatch.Phase.Fight,"Real-time Player -> Girlfriend countdown starts");
                int enemyXBefore=m.Enemies[0].X;
                // Pressing Shoot or Bomb during Player -> Girlfriend countdown cannot cancel the handoff, and combat keeps moving!
                m.Step(new TwinFlight.Pad{Shoot=true,Bomb=true});
                Check(m.IsHandoffCountingDown && !m.Assisted,"Player -> Girlfriend countdown is non-cancellable");
                bool enemyMoved=m.Enemies[0].X!=enemyXBefore;
                for(int i=0;i<59;i++)
                {
                    m.Step(default);
                    if(m.Enemies[0].X!=enemyXBefore) enemyMoved=true;
                }
                Check(m.Assisted && !m.IsHandoffCountingDown && enemyMoved,"Combat continues during 3-2-1 and hands over to Girlfriend");
                for(int i=0;i<800 && !m.IsHandoffCountingDown;i++) m.Step(default);
                Check(m.IsHandoffCountingDown && m.Assisted,"Girlfriend -> Player prompt starts");
                // Arcade B (Bomb) button must NOT accidentally switch back; only circular 交代 touch button (takeBack: true) switches back!
                m.Step(new TwinFlight.Pad{Bomb=true});
                Check(m.IsHandoffCountingDown && m.Assisted,"Arcade B button does not trigger take-back");
                for(int i=0;i<59;i++) m.Step(default);
                Check(m.Assisted && !m.IsHandoffCountingDown,"4.0s timeout keeps Girlfriend playing");
                for(int i=0;i<800 && !m.IsHandoffCountingDown;i++) m.Step(default);
                Check(m.IsHandoffCountingDown && m.Assisted,"Second Girlfriend -> Player prompt");
                // Verify FUN_0072f3a8 distraction pause when touched during Assisted control
                for(int i=0;i<14;i++) m.Step(default,partnerDistracted:true);
                Check(m.LastControlOctant==0 && m.Player.Active==0 && m.Player.Jump==0,"Touch talk distraction pauses Girlfriend AI inputs");
                m.Step(default,takeBack:true);
                Check(!m.Assisted && !m.IsHandoffCountingDown,"Tapping circular 交代 button returns control to Player");
            }
            // Verify all 3 heroines × 5 personality Assisted AI profiles execute cleanly
            for(int g=0;g<3;g++)
            for(int p=0;p<5;p++)
            {
                var pm=new KungMatch(2,g,true,31+p,personality:p);
                for(int i=0;i<30;i++) pm.Step(default);
                for(int i=0;i<800 && !pm.Assisted;i++) pm.Step(default);
                Check(pm.Assisted,$"Heroine {g} personality {p} enters Assisted control");
                for(int i=0;i<90;i++) pm.Step(default);
            }
            var loss=Ready(1,-1,false);
            for(int i=0;i<4000 && !loss.Over;i++) loss.Step(default);
            Check(loss.State==KungMatch.Phase.Lost && loss.Stock==0,"Game over");

            // Stage 5 Feedle dual-portal wave respawn, Stage 7 Club frontal shield deflection, Stage 4 Pole weapon clash parry
            var s5=Ready(5);
            s5.Player.X=154; s5.Player.Facing=1;
            s5.Step(new TwinFlight.Pad{X=1,Shoot=true});
            Check(s5.Rival==7 && s5.Enemies[0].RespawnTicks>0 && s5.Enemies[0].Pose==6,"Stage 5 Feedle hit triggers portal respawn");
            for(int i=0;i<8;i++) s5.Step(default);
            Check(s5.Enemies[0].RespawnTicks==0 && (s5.Enemies[0].X<=50 || s5.Enemies[0].X>=190),"Stage 5 Feedle emerges from arena portal");

            var s7=Ready(7);
            s7.Player.X=150; s7.Player.Facing=1;
            s7.Enemies[0].X=172; s7.Enemies[0].Facing=-1; s7.Enemies[0].Windup=3;
            s7.Step(new TwinFlight.Pad{X=1,Shoot=true});
            Check(s7.Rival==8 && s7.SparkClip==2,"Stage 7 Club shield deflects frontal mid-punch during guard windup");

            var s4=Ready(4);
            s4.Player.X=146; s4.Player.Facing=1;
            s4.Enemies[0].X=172; s4.Enemies[0].Facing=-1; s4.Enemies[0].Active=3; s4.Enemies[0].Height=19; s4.Enemies[0].Reach=52;
            s4.Step(new TwinFlight.Pad{X=1,Shoot=true});
            Check(s4.Rival==8 && s4.Health==8 && s4.SparkClip==2,"Stage 4 Pole weapon clash parry");
        }
    }
}
#endif
