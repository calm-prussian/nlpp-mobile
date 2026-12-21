using System;
using System.Collections.Generic;

namespace LovePlus.Demo.Bee
{
    internal sealed partial class TwinFlight
    {
        internal enum Phase { Ready, Flying, Clear, Lost, Won }
        internal enum Kind { Enemy, Satellite, Ground, Cloud, Bell, Prize, Boss, Bullet, Shot, Bomb, Burst, Points, Rescue }
        internal sealed class Item
        {
            internal Kind K;
            internal Item Parent;
            internal Pilot Lock;
            internal float X,Y,Vx,Vy,Start,Target;
            internal int Age,Type,Index,Life=1,Owner,Hits,Flash,Delay;
            internal bool Dead;
            internal bool Close(float x,float y,float radius) =>
                (X-x)*(X-x)+(Y-y)*(Y-y)<radius*radius;
        }
        internal struct Pad
        {
            internal float X,Y;
            internal bool Shoot,Bomb;
        }
        internal sealed class Pilot
        {
            internal float X,Y;
            internal int Score,Stock=2,Shield,Speed,Invincible,Respawn,Gun,Cool,BombCool,Arms=2;
            internal bool Clone;
            internal readonly float[] TrailX=new float[32], TrailY=new float[32];
            internal bool Active => Stock>=0 && Respawn==0;
            internal void Place(float x)
            {
                X=x; Y=204; Invincible=120; Cool=BombCool=0;
                for(int i=0;i<32;i++){TrailX[i]=x; TrailY[i]=Y;}
            }
        }

        readonly Random rng;
        readonly int girl;
        readonly TwinStage[] stages;
        internal readonly List<Item> Items=new List<Item>(256);
        internal readonly Pilot[] Players;
        internal readonly bool Pair;
        internal readonly bool Invulnerable;
        internal TwinStage Stage {get; private set;}
        internal Phase State {get; private set;}
        internal int Tick,Time,Chain,LoanTime;
        internal bool Joined;
        internal int TeamScore => Math.Min(99999999,Players[0].Score+(Pair?Players[1].Score:0));
        internal Action<int> Sound;
        internal Action<int> Reaction;
        internal Action<int> Music;
        int cursor,waitForLoan,combo,joinCooldown;
        bool asked;
        Pad ai;
        int pilotClock, slowFrom, slowUntil;
        readonly Random pilotRandom;
        internal int StageMusic => Stage.Number%2==1 ? 2 : 3;
        internal int Difficulty
        {
            get
            {
                Pilot a=Players[0], b=Pair?Players[1]:null;
                int basis=a.Gun==0 && b?.Gun==0 ? 40 : a.Gun==2 && b?.Gun==2 ? 75 : 50;
                if(a.Clone || b?.Clone==true) basis+=30;
                if(a.Shield>0 || b?.Shield>0) basis+=50;
                return Math.Min(220,(8*(Stage.Number-1)+basis)/4);
            }
        }

        internal TwinFlight(TwinStage[] stages,int partner,int seed,int startStage=1,bool invulnerable=false)
        {
            this.stages=stages;
            pilotRandom=new Random(seed ^ 0x5413b4);
            rng=new Random(seed); girl=partner; Pair=partner>=0;
            Players=Pair?new[]{new Pilot(),new Pilot()}:new[]{new Pilot()};
            if(startStage<1 || startStage>stages.Length) throw new ArgumentOutOfRangeException(nameof(startStage));
            Invulnerable=invulnerable;
            Begin(startStage-1);
        }

        void Begin(int number)
        {
            Stage=stages[number]; cursor=Stage.Events.Length-1;
            Items.Clear(); State=Phase.Ready; Time=Tick=combo=joinCooldown=0;
            Joined=false; ai=default;
            for(int i=0;i<Players.Length;i++) Players[i].Place(Pair?84+i*72:120);
            Music?.Invoke(StageMusic);
        }

        Item Spawn(Kind kind,float x,float y,int type=0,float vx=0,float vy=0)
        {
            var it=new Item{K=kind,X=x,Y=y,Start=x,Type=type,Vx=vx,Vy=vy};
            Items.Add(it); return it;
        }

        internal void Award(int owner,int value)
        {
            if(owner==2) { Award(0,value/2); Award(1,value/2); return; }
            var p=Players[owner];
            if(p.Score<950000 && (p.Score+100000)/150000 < (p.Score+value+100000)/150000 && p.Stock<10)
            { p.Stock++; Sound?.Invoke(2); }
            p.Score=Math.Min(99999999,p.Score+value);
        }

        internal void Lend(bool accept)
        {
            if(LoanTime<=0) return;
            LoanTime=0;
            if(accept) Borrow(1);
        }
        internal void Borrow(int who)
        {
            if(!Pair || Players[who].Stock>=0 || Players[1-who].Stock<1) return;
            Players[1-who].Stock--; Players[who].Stock=0; Players[who].Respawn=1;
            Sound?.Invoke(2);
            if(who==0) Reaction?.Invoke(241);
        }

        internal void Step(Pad input)
        {
            if(State==Phase.Lost || State==Phase.Won) return;
            if(LoanTime>0){ LoanTime--; return; }
            Time++;
            if(State==Phase.Ready)
            {
                if(Time>=90) { State=Phase.Flying; Time=0; }
                return;
            }
            if(State==Phase.Clear)
            {
                if(Time>=160)
                {
                    if(Stage.Number==5){ State=Phase.Won;  }
                    else Begin(Stage.Number);
                }
                return;
            }
            Tick++;
            if(Tick==16) Sound?.Invoke(36+Stage.Number);
            // The file is consumed backwards. Sorting changes the timing of several waves.
            while(cursor>=0 && Stage.Events[cursor].Tick<Tick) Dispatch(Stage.Events[cursor--]);
            if(Pair)
            {
                if(!Players[1].Active) ai=default;
                else
                {
                    if(pilotClock%3==0) ai=Think();
                    pilotClock++;
                }
            }
            for(int i=0;i<Players.Length;i++) Fly(i,i==0?input:ai);
            if(Pair) Team(input);
            int end=Items.Count;
            for(int i=0;i<end;i++)
            {
                var it=Items[i];
                if(it.Dead) continue;
                if(it.Delay>0){ it.Delay--; continue; }
                it.Age++;
                if(it.Flash>0) it.Flash--;
                Advance(it);
            }
            for(int i=0;i<end;i++)
            {
                var it=Items[i];
                if(it.Dead || it.Delay>0 || it.Age==0) continue;
                if(State==Phase.Clear) break;
                if(it.K==Kind.Shot || it.K==Kind.Bomb) Hit(it,end);
                else for(int j=0;j<Players.Length && !it.Dead;j++)
                    if(Players[j].Active) Contact(it,j);
            }
            Items.RemoveAll(it=>it.Dead);
            if(Players[0].Stock<0 && (!Pair || Players[1].Stock<0))
            { State=Phase.Lost; Time=0;  }
            else if(Pair && Players[1].Stock<0 && Players[0].Stock>0 && !asked && ++waitForLoan>=300)
            { LoanTime=150; asked=true; }
        }

        void Fly(int index,Pad pad)
        {
            var p=Players[index];
            if(p.Stock<0) return;
            if(p.Respawn>0){ if(--p.Respawn==0) p.Place(Pair?84+index*72:120); return; }
            if(p.Invincible>0) p.Invincible--;
            float length=(float)Math.Sqrt(pad.X*pad.X+pad.Y*pad.Y);
            float speed=(1.6f+Math.Min(5,p.Speed)*.35f)/Math.Max(1,length);
            p.X=Math.Max(9,Math.Min(231,p.X+speed*pad.X));
            p.Y=Math.Max(10,Math.Min(230,p.Y+speed*pad.Y));
            p.TrailX[Tick%32]=p.X; p.TrailY[Tick%32]=p.Y;
            if(p.Cool>0) p.Cool--;
            if(p.BombCool>0) p.BombCool--;
            if(pad.Shoot && p.Cool==0 && (!Joined || index==0))
            {
                p.Cool=8;
                if(Joined) Fire(2,(p.X+Players[1].X)/2,p.Y,2);
                else
                {
                    Fire(index,p.X,p.Y,p.Gun);
                    if(p.Clone) for(int a=1;a<=2;a++)
                    {
                        int k=(Tick+32-10*a)%32;
                        Fire(index,p.TrailX[k],p.TrailY[k],p.Gun);
                    }
                }
                if(index==0) Sound?.Invoke(1);
            }
            if(pad.Bomb && p.BombCool==0 && p.Arms>0)
            {
                p.BombCool=26;
                for(int i=0;i<p.Arms;i++)
                    Spawn(Kind.Bomb,p.X+(i==0?-6:6),p.Y,0,0,-2.5f).Owner=index;
                Sound?.Invoke(3);
            }
        }

        void Fire(int owner,float x,float y,int gun)
        {
            if(gun==1) Spawn(Kind.Shot,x-4,y-8,gun,0,-4).Owner=owner;
            Spawn(Kind.Shot,x+(gun==1?4:0),y-8,gun,0,-4).Owner=owner;
        }

        void Team(Pad pad)
        {
            var a=Players[0]; var b=Players[1];
            if(!a.Active || !b.Active){ Joined=false; combo=0; return; }
            if(joinCooldown>0) joinCooldown--;
            if(Joined)
            {
                if(pad.X*(b.X-a.X)<0 && ai.X*pad.X<0 || pad.Bomb)
                { Joined=false; joinCooldown=50; }
                else { float dir=b.X>=a.X?1:-1; a.X=Math.Max(24,Math.Min(216,a.X)); b.X=a.X+dir*15; b.Y=a.Y; }
            }
            else if(joinCooldown==0 && Math.Abs(a.X-b.X)<19 && Math.Abs(a.Y-b.Y)<17)
            {
                if(Math.Abs(a.Y-b.Y)<7 && a.Arms>0 && b.Arms>0){ Joined=true; Sound?.Invoke(5); Reaction?.Invoke(171); }
                else if(pad.Y!=0){ combo=10; joinCooldown=90; Reaction?.Invoke(172); }
            }
            if(combo>0)
            {
                if(combo==10 || combo==7 || combo==4) Fire(2,a.X,Math.Min(a.Y,b.Y),2);
                combo--;
            }
        }

        // -1 accepts any coloured power-up, whereas 0 targets score bells.
        internal int PreferredBell(Pilot p)
        {
            if(girl==0) return p.Shield<=2?4:-1;
            if(girl==1) return p.Speed<3?2:p.Gun!=0?1:!p.Clone?3:-1;
            return 0;
        }

        Pad Think()
        {
            Pilot p=Players[1]; if(!p.Active) return default;
            int prefer=PreferredBell(p);
            // Base interval from the flight controller. Its optional fatigue
            // modifiers have no verified date-state binding yet.
            if(pilotClock>=slowUntil)
            {
                slowFrom=pilotClock+1800+pilotRandom.Next(450);
                slowUntil=slowFrom+90+pilotRandom.Next(90);
            }
            bool attack=pilotClock%9==0 && (pilotClock<slowFrom || pilotClock%2==0);
            float left=9,right=231;
            if(girl==2 && Players[0].Active)
            {
                left=Math.Max(left,Players[0].X-60);
                right=Math.Min(right,Players[0].X+60);
            }
            float tx=Math.Max(left,Math.Min(right,154));
            float ty=184, best=999, danger=0;
            bool bomb=false, hold=false, target=false;
            float nearest=float.MaxValue;
            foreach(var it in Items)
            {
                if(it.Dead || it.Delay>0 || it.K==Kind.Cloud && it.Type!=0) continue;
                float dx=it.X-p.X, dy=p.Y-it.Y;
                if(it.K==Kind.Ground && Math.Abs(dx)<14 && dy>28 && dy<78) bomb=true;
                if((it.K==Kind.Bullet || it.K==Kind.Enemy) && dy>-6 && dy<40 && Math.Abs(dx)<19)
                {
                    float dist=dx*dx+dy*dy;
                    if(dist<nearest)
                    {
                        nearest=dist;
                        danger=p.X<22?1:p.X>218?-1:dx<0?1:-1;
                    }
                }
                float cost=Math.Abs(dx)+Math.Abs(dy)*.25f;
                if((it.X>=left && it.X<=right) && (it.K==Kind.Prize || it.K==Kind.Bell && (prefer<0?it.Type>=1 && it.Type<=4:it.Type==prefer)))
                { cost-=200; if(cost<best){ best=cost; tx=it.X; ty=it.Y; hold=true; } }
                else if(dy>0 && (it.K==Kind.Boss || it.K==Kind.Enemy || it.K==Kind.Cloud || it.K==Kind.Bell))
                {
                    target=true;
                    if(cost<best){ best=cost; tx=it.X; ty=185; hold=false; }
                }
            }
            tx=Math.Max(left,Math.Min(right,tx));
            return new Pad{X=danger!=0?danger:Math.Abs(tx-p.X)<2?0:Math.Sign(tx-p.X), Y=Math.Abs(ty-p.Y)>4?Math.Sign(ty-p.Y):0,
                Shoot=attack && target && !hold, Bomb=bomb && attack};
        }
    }
}
