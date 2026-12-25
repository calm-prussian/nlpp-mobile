using System;
using System.Collections.Generic;

namespace LovePlus.Demo.Bee
{
    internal sealed partial class TwinFlight
    {
        internal enum Phase { Ready, Flying, Clear, Lost, Won }
        internal enum JoinFormation { None, SideBySide, Stacked }
        internal enum Kind { Enemy, Satellite, Ground, Cloud, Bell, Prize, Boss, Bullet, Shot, Bomb, Burst, Points, Rescue, Egg }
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
            internal float X,Y,SpawnY=204f,HitX,HitY;
            internal int Score,Stock=2,Shield,Speed,Invincible,Respawn,Gun,Cool,BombCool,Arms=2;
            internal int SpawnTicks,HitTicks,BombArm;
            internal bool Clone,AmbulanceUsed;
            internal readonly float[] TrailX=new float[32], TrailY=new float[32];
            internal bool Active => Stock>=0 && Respawn==0;
            internal void Place(float x)
            {
                X=x; Y=204; SpawnY=248f; SpawnTicks=150; Invincible=150; Cool=BombCool=0; HitTicks=0;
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
        internal int Tick,Time,Chain,LoanTime,LoopCount;
        internal JoinFormation Formation { get; private set; }
        internal bool Joined => Formation != JoinFormation.None;
        internal bool RefusedLoan, Enraged;
        bool bossActive;
        int activeMusicTrack;
        internal int TeamScore => Math.Min(99999999,Players[0].Score+(Pair?Players[1].Score:0));
        internal Action<int> Sound;
        internal Action<int> Reaction;
        internal Action<int> Music;
        internal Action<int> MiracleCandidate; // slot 0: 1P 0-stock KO, 1: mid-stage, 2: arm lost
        int cursor,waitForLoan,waitForReverseLoan,combo,joinCooldown,groundKillCycle;
        bool asked;
        Pad ai;
        int pilotClock, slowFrom, slowUntil;
        readonly Random pilotRandom;
        internal int StageMusic => Stage.Number%2==1 ? 2 : 3;
        internal int DesiredFlightMusic
        {
            get
            {
                if(bossActive) return 8;
                if(Players[0].Invincible>150 || Enraged) return 6;
                foreach(var p in Players)
                    if(p.Active && (p.Gun>=1 || p.Clone || p.Shield>0)) return 5;
                return StageMusic;
            }
        }
        void SyncFlightMusic()
        {
            if(State!=Phase.Flying && State!=Phase.Ready) return;
            int want=DesiredFlightMusic;
            if(want!=activeMusicTrack)
            {
                activeMusicTrack=want;
                Music?.Invoke(want);
            }
        }
        internal int Difficulty
        {
            get
            {
                if(Enraged) return 220;
                Pilot a=Players[0], b=Pair?Players[1]:null;
                int basis=a.Gun==0 && b?.Gun==0 ? 40 : a.Gun>=2 && b?.Gun>=2 ? 75 : 50;
                if(a.Clone || b?.Clone==true) basis+=30;
                if(a.Shield>0 || b?.Shield>0) basis+=50;
                return Math.Min(220,LoopCount*35+(8*(Stage.Number-1)+basis)/4);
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
            Formation=JoinFormation.None; bossActive=false; ai=default;
            for(int i=0;i<Players.Length;i++) Players[i].Place(i==0?100f:140f);
            activeMusicTrack=StageMusic;
            Music?.Invoke(activeMusicTrack);
        }

        internal void StartNextLoop()
        {
            if(State!=Phase.Won) return;
            LoopCount++;
            Begin(0);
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
            else RefusedLoan=true;
        }

        internal void Borrow(int who)
        {
            if(!Pair || Players[who].Stock>=0 || Players[1-who].Stock<1) return;
            Players[1-who].Stock--; Players[who].Stock=0; Players[who].Respawn=1;
            if(State==Phase.Lost) State=Phase.Flying;
            Sound?.Invoke(2);
            if(who==0) Reaction?.Invoke(241);
        }

        // Miracle outcomes (0x52f514 / 0x53d478 / 0x53d364 / 0x53d558)
        internal void ApplyMiracleAutoRevive()
        {
            var p=Players[0];
            if(p.Stock<0) p.Stock=0;
            p.Respawn=1; p.Invincible=240; p.Arms=2;
            if(State==Phase.Lost) State=Phase.Flying;
            Sound?.Invoke(2);
        }

        internal void ApplyMiracleBellShower()
        {
            foreach(var it in Items) if(it.K==Kind.Bullet) it.Dead=true;
            for(int i=0;i<10;i++)
                Spawn(Kind.Bell,20+i*22,24+(i%2)*14,i%5,(i%2==0?.5f:-.5f),-1.4f);
            Sound?.Invoke(9);
        }

        internal void ApplyMiracleInvincibility(int ticks=300)
        {
            Players[0].Invincible=Math.Max(Players[0].Invincible,ticks);
            Sound?.Invoke(9);
            SyncFlightMusic();
        }

        internal void ApplyMiracleRevengeExplosion()
        {
            var p=Players[0];
            p.HitX=p.X; p.HitY=p.Y; p.HitTicks=32;
            p.Shield=0; p.Stock=-1; p.Respawn=0;
            Formation=JoinFormation.None;
            Spawn(Kind.Burst,p.X,p.Y,2);
            Sound?.Invoke(11);
            if(!Pair || Players[1].Stock<0) { State=Phase.Lost; Time=0; activeMusicTrack=11; Music?.Invoke(11); }
        }

        internal void Step(Pad input)
        {
            if(State==Phase.Lost || State==Phase.Won) return;
            if(LoanTime>0){ LoanTime--; return; }
            Time++;
            if(State==Phase.Ready)
            {
                for(int i=0;i<Players.Length;i++)
                {
                    var pl=Players[i];
                    if(pl.SpawnY>204f) pl.SpawnY=Math.Max(204f,pl.SpawnY-2.75f);
                    if(pl.SpawnTicks>0) pl.SpawnTicks--;
                }
                if(Time>=90) { State=Phase.Flying; Time=0; }
                return;
            }
            if(State==Phase.Clear)
            {
                if(Time==60 && Pair && rng.Next(2)==0) MiracleCandidate?.Invoke(1);
                if(Time>=160)
                {
                    if(Stage.Number==5){ State=Phase.Won; activeMusicTrack=10; Music?.Invoke(10); }
                    else Begin(Stage.Number);
                }
                return;
            }
            Tick++;
            SyncFlightMusic();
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
            { State=Phase.Lost; Time=0; activeMusicTrack=11; Music?.Invoke(11); }
            else if(Pair && Players[0].Stock<0 && Players[1].Stock>0)
            {
                if(++waitForReverseLoan>=120) { waitForReverseLoan=0; Borrow(0); }
            }
            else if(Pair && Players[1].Stock<0 && Players[0].Stock>0 && !RefusedLoan && !asked && ++waitForLoan>=300)
            { LoanTime=150; asked=true; }
            else if(Pair && LoanTime==0 && asked && Players[1].Stock<0 && Players[0].Stock>0 && !RefusedLoan)
            { asked=false; waitForLoan=0; }
            else waitForReverseLoan=0;
        }

        void Fly(int index,Pad pad)
        {
            var p=Players[index];
            if(p.HitTicks>0) p.HitTicks--;
            if(p.Stock<0) return;
            if(p.Respawn>0){ if(--p.Respawn==0) p.Place(index==0?100f:140f); return; }
            if(p.SpawnY>204f) p.SpawnY=Math.Max(204f,p.SpawnY-2.75f);
            if(p.SpawnTicks>0) p.SpawnTicks--;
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
                p.Cool=Formation==JoinFormation.Stacked?12:8;
                if(Formation==JoinFormation.SideBySide)
                {
                    FireJoinedFireball((p.X+Players[1].X)*.5f,(p.Y+Players[1].Y)*.5f);
                    Sound?.Invoke(16); // SE_MG2_016 (0x2100000f Fiery Phoenix Wave)
                }
                else if(Formation==JoinFormation.Stacked)
                {
                    FireJoinedStarBurst(p.X,p.Y-4);
                    Sound?.Invoke(15); // SE_MG2_015 (0x2100000e Star Burst)
                }
                else
                {
                    Fire(index,p.X,p.Y,p.Gun);
                    if(p.Clone) for(int a=1;a<=2;a++)
                    {
                        int k=(Tick+32-10*a)%32;
                        Fire(index,p.TrailX[k],p.TrailY[k],p.Gun);
                    }
                    if(index==0) Sound?.Invoke(p.Gun==3?22:p.Gun==1?3:1);
                }
            }
            if(pad.Bomb && p.BombCool==0 && p.Arms>0)
            {
                // FUN_0053ab90 + FUN_0053701c: alternates left/right glove, arcing from (X ± 12, Y) into Sight (X, Y - 72)
                int arm=p.Arms==1?0:(p.BombArm^=1);
                p.BombCool=p.Arms>1?15:24;
                float ox=arm==0?-12f:12f;
                float vx=arm==0?0.49f:-0.49f;
                Spawn(Kind.Bomb,p.X+ox,p.Y,0,vx,-2.96f).Owner=index;
                Sound?.Invoke(3);
            }
        }

        void Fire(int owner,float x,float y,int gun)
        {
            if(gun==3) // 3-Way Shot (FUN_0053b4ec: 1:2 slope fan (-0.447,-0.894), (0,-1), (+0.447,-0.894))
            {
                Spawn(Kind.Shot,x-4,y-8,0,-1.83f,-3.67f).Owner=owner;
                Spawn(Kind.Shot,x,y-9,0,0,-4.1f).Owner=owner;
                Spawn(Kind.Shot,x+4,y-8,0,1.83f,-3.67f).Owner=owner;
                return;
            }
            if(gun==1)
            {
                // White Bell Twin Cannon: Layout 29 Pic_W_Shot01 (FUN_00533edc param_2 == 1)
                Spawn(Kind.Shot,x,y-9,1,0,-4.4f).Owner=owner;
                return;
            }
            Spawn(Kind.Shot,x,y-8,0,0,-4f).Owner=owner;
        }

        // Side-by-side hand-hold (FUN_0053cda8 + FUN_00533edc param_2 == 2):
        // Fiery Phoenix Wave (Layout 6 Pic_Bullet01, 16x32) from midpoint ((p1.X+p2.X)*0.5, (p1.Y+p2.Y)*0.5 - 15).
        void FireJoinedFireball(float cx,float y)
        {
            var center=Spawn(Kind.Shot,cx,y-15f,2,0f,-5.2f);
            center.Owner=2; center.Life=2; center.Index=0;
            var leftWing=Spawn(Kind.Shot,cx-7f,y-12f,2,-.18f,-5.2f);
            leftWing.Owner=2; leftWing.Life=2; leftWing.Index=1;
            var rightWing=Spawn(Kind.Shot,cx+7f,y-12f,2,.18f,-5.2f);
            rightWing.Owner=2; rightWing.Life=2; rightWing.Index=1;
        }

        // Stacked vertical overlap: 8-way radial Star Burst around the docked pair.
        void FireJoinedStarBurst(float cx,float cy)
        {
            for(int dir=0;dir<8;dir++)
            {
                double ang=dir*Math.PI/4.0;
                var star=Spawn(Kind.Shot,cx,cy,3,(float)Math.Cos(ang)*3.6f,(float)Math.Sin(ang)*3.6f);
                star.Owner=2;
            }
        }

        void Team(Pad pad)
        {
            var a=Players[0]; var b=Players[1];
            if(!a.Active || !b.Active){ Formation=JoinFormation.None; combo=0; return; }
            if(joinCooldown>0) joinCooldown--;
            if(Formation==JoinFormation.SideBySide)
            {
                if((pad.X*(b.X-a.X)<0 && ai.X*pad.X<0) || pad.Bomb)
                { Formation=JoinFormation.None; joinCooldown=50; }
                else { float dir=b.X>=a.X?1:-1; a.X=Math.Max(24,Math.Min(216,a.X)); b.X=a.X+dir*15; b.Y=a.Y; }
            }
            else if(Formation==JoinFormation.Stacked)
            {
                if((Math.Abs(pad.X)>.7f && Math.Abs(pad.Y)<.2f && ai.X*pad.X<0) || pad.Bomb)
                { Formation=JoinFormation.None; joinCooldown=50; }
                else { a.Y=Math.Max(16,Math.Min(216,a.Y)); b.X=a.X; b.Y=Math.Min(230,a.Y+12); }
            }
            else if(joinCooldown==0 && Math.Abs(a.X-b.X)<19 && Math.Abs(a.Y-b.Y)<18)
            {
                float adx=Math.Abs(a.X-b.X), ady=Math.Abs(a.Y-b.Y);
                if(ady<7 && a.Arms>0 && b.Arms>0)
                {
                    Formation=JoinFormation.SideBySide;
                    Sound?.Invoke(5);
                    Reaction?.Invoke(251);
                }
                else if(adx<7 && ady>=6)
                {
                    Formation=JoinFormation.Stacked;
                    Sound?.Invoke(5);
                    Reaction?.Invoke(251);
                }
                else if(pad.Y!=0)
                {
                    combo=10; joinCooldown=90;
                    Sound?.Invoke(15); // SE_MG2_015 (0x2100000e bump 3-way fan)
                    Reaction?.Invoke(251);
                }
            }
            if(combo>0)
            {
                // FUN_00537e18 (+0xa0 == 10, 7, 4): front plane fires 3-shot fan (up, right-diag, left-diag)
                float bx = a.Y <= b.Y ? a.X : b.X;
                float by = Math.Min(a.Y, b.Y) - 8f;
                if(combo==10) Spawn(Kind.Shot,bx,by,0,0f,-4.8f).Owner=2;
                else if(combo==7) Spawn(Kind.Shot,bx,by,0,2.15f,-4.3f).Owner=2;
                else if(combo==4) Spawn(Kind.Shot,bx,by,0,-2.15f,-4.3f).Owner=2;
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
