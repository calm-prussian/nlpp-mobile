#if UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;
using LovePlus.Scenario;

namespace LovePlus.Demo.Bee
{
    public static class TwinFlightSmoke
    {
        static void Check(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException(message);
        }

        static void TestConversation()
        {
            var chat=new TwinConversation(3);
            var seen=new System.Collections.Generic.HashSet<int>();
            for(int i=0;i<1799;i++) Check(chat.Check(false)==0,"Early question");
            for(int i=0;i<10;i++)
            {
                int q=chat.Check(true);
                Check(q>=21 && q<=30 && seen.Add(q),"Invalid or repeated question");
                Check(chat.Check(true)==0,"Overlapping questions");
                for(int j=0;j<134;j++) Check(chat.TickAnswer()==0,"Early timeout");
                int option=i%4;
                int reaction=option==3?chat.TickAnswer():chat.Answer(option);
                Check(reaction/10==(option==3?16:option==0?14:15),"Incorrect response");
                Check(!chat.Asking && chat.Answer(0)==0,"Duplicate response");
            }
        }

        static void TestStandings()
        {
            int[] board={900,800,700,600,500,400,300,200,100,50};
            Check(TwinHost.InsertScore(board,55)==0 && board[9]==50,"Outside the top nine");
            Check(TwinHost.InsertScore(board,100)==9 && board[9]==100,"Ninth place");
            Check(TwinHost.InsertScore(board,500)==5 && board[5]==500,"Tied placement");
            Check(TwinHost.InsertScore(board,1000)==1 && board[1]==900,"New high score");
        }

        static void TestMenu()
        {
            var state=new ScenarioGameState();
            var special=new LovePlusLoverSpecialItemState(state);
            special.InitializeNewSave();
            Check(!System.Linq.Enumerable.Contains(LovePlusLoverMiniGameMenu.Read(state,out _),1),"Locked solo");
            special.Acquire(0x91);
            Check(System.Linq.Enumerable.Contains(LovePlusLoverMiniGameMenu.Read(state,out _),1),"Unlocked solo");
        }

        public static void Run()
        {
            TestConversation();
            TestMenu();
            TestStandings();
            string path=Environment.GetEnvironmentVariable("TWIN_TEST_PACK");
            if(!File.Exists(path)) throw new FileNotFoundException("Set TWIN_TEST_PACK to a private supplement");
            using(var art=new TwinArt())
            {
                art.Load(path);
                for(int girl=-1;girl<3;girl++)
                {
                    var flight=new TwinFlight(art.Stages,girl,23);
                    int levels=0;
                    for(int i=0;i<60000 && flight.State!=TwinFlight.Phase.Won;i++)
                    {
                        foreach(var p in flight.Players) p.Invincible=100;
                        var boss=flight.Items.Find(it=>it.K==TwinFlight.Kind.Boss);
                        if(boss!=null && flight.Stage.Number!=levels)
                        {
                            levels++;
                            Check(flight.Stage.Number==levels,"Skipped a stage");
                            int hp=levels==1?40:levels==2?50:60;
                            Check(boss.Life==(girl<0?hp:hp*3/2),"Boss health");
                        }
                        flight.Step(new TwinFlight.Pad{Shoot=true,Bomb=true,X=Math.Sign((boss?.X??120)-flight.Players[0].X)});
                        Check(flight.Items.Count<500,"Object count");
                    }
                    Check(flight.State==TwinFlight.Phase.Won && levels==5,"Stage progression");
                }
                for(int girl=-1;girl<3;girl++)
                for(int stage=1;stage<=5;stage++)
                foreach(bool protect in new[]{false,true})
                {
                    var trial=new TwinFlight(art.Stages,girl,23,stage,protect);
                    Check(trial.Stage.Number==stage && trial.Pair==(girl>=0),"Test setup");
                    for(int i=0;i<91;i++) trial.Step(default);
                    foreach(var pilot in trial.Players)
                    {
                        pilot.Invincible=0;
                        trial.Items.Add(new TwinFlight.Item{K=TwinFlight.Kind.Bullet,X=pilot.X,Y=pilot.Y});
                    }
                    trial.Step(default);
                    foreach(var pilot in trial.Players)
                        Check(pilot.Stock==(protect?2:1),"Test damage");
                }
                var g=new TwinFlight(art.Stages,0,2);
                Check(g.PreferredBell(g.Players[1])==4,"Shield preference");
                g.Players[1].Shield=3;
                Check(g.PreferredBell(g.Players[1])==-1,"Accept coloured bells");
                g.Players[1].Shield=0;
                var rinko=new TwinFlight(art.Stages,1,12);
                var wing=rinko.Players[1];
                Check(rinko.PreferredBell(wing)==2,"Speed preference");
                wing.Speed=3;
                Check(rinko.PreferredBell(wing)==3,"Clone preference");
                wing.Clone=true;
                Check(rinko.PreferredBell(wing)==-1,"Clone already active");
                wing.Gun=1;
                Check(rinko.PreferredBell(wing)==1,"Gun preference");
                var bell=new TwinFlight.Item();
                for(int i=1;i<=31;i++)
                {
                    g.RingBell(bell,2,1);
                    Check(bell.Type==(i==5?2:i==10?1:i==15?3:i==20?4:i>=30?5:0),"Bell hit "+i);
                }
                Check(bell.Dead && g.Players[0].Score==7500 && g.Players[1].Score==7500,"Shared points");
                g.Award(0,42500);
                Check(g.Players[0].Stock==3,"Extra life");
                g.Players[1].Stock=-1;
                g.LoanTime=150; g.Lend(true);
                Check(g.Players[0].Stock==2 && g.Players[1].Stock==0,"Loan");
                var solo=new TwinFlight(art.Stages,-1,42);
                for(int i=0;i<30000 && solo.State!=TwinFlight.Phase.Lost;i++) solo.Step(default);
                Check(solo.State==TwinFlight.Phase.Lost,"Defeat");
            }
            Debug.Log("TWIN_FLIGHT_SMOKE_OK");
        }
    }
}
#endif
