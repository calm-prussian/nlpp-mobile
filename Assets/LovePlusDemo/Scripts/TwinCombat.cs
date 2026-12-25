using System;

namespace LovePlus.Demo.Bee
{
    internal sealed partial class TwinFlight
    {
        static readonly int[][] Counts={
            new[]{3,3,3,4,3}, new[]{3,4,3,3,3,4}, new[]{3,4,4,4,4,3},
            new[]{4,3,3,4,4,3,4}, new[]{5,4,3,4,3,3,3,4,4,4}
        };
        static readonly int[] Health={40,50,60,60,60};
        static readonly int[] Bonus={500,1000,5000,10000};
        static float Sin(double angle)=>(float)Math.Sin(angle);
        static float Cos(double angle)=>(float)Math.Cos(angle);

        Pilot Target()
        {
            if(!Pair) return Players[0].Active ? Players[0] : null;
            if(!Players[0].Active) return Players[1].Active ? Players[1] : null;
            return Players[1].Active ? Players[rng.Next(2)] : Players[0];
        }

        void Dispatch(TwinStage.Entry e)
        {
            int level=Stage.Number-1;
            if(e.Kind==0)
            {
                Spawn(Kind.Cloud,rng.Next(64,177),-14,e.Type,0,.5f);
                return;
            }
            if(e.Kind==2)
            {
                var boss=Spawn(Kind.Boss,120,level==0?-32:-40,level);
                if(level==0) for(int k=0;k<6;k++) Satellite(boss,k);
                int baseHp=Health[level]*(Pair?3:2)/2;
                boss.Life=baseHp+baseHp*LoopCount/4;
                bossActive=true;
                activeMusicTrack=8;
                Sound?.Invoke(42+level); Music?.Invoke(8);
                return;
            }
            var target=Target();
            if(target==null) return;
            if(e.Type>=101 && e.Type<=103)
            {
                Spawn(Kind.Ground,e.X,-12,e.Type-101,0,.5f);
                return;
            }
            if(e.Type>=Counts[level].Length) return;
            int count=Counts[level][e.Type];
            float side=target.X<120?1:-1;
            for(int i=0;i<count;i++)
            {
                var enemy=Spawn(Kind.Enemy,120+side*130,-10,e.Type);
                enemy.Target=target.X;
                enemy.Delay=i*13;
                if(level==0 && e.Type==0)
                {
                    enemy.X=side>0?240:0;
                    enemy.Y=-20; enemy.Delay=i*16;
                    Direct(enemy,target,2);
                    continue;
                }
                enemy.Index=i;
                enemy.Vx=-side;
                if(e.Type==3 || e.Type==5 || e.Type==8 || level==3 && e.Type==0)
                    enemy.Start=enemy.X=rng.Next(18,223);
            }
        }

        void Aim(Item it,int count,float speed)
        {
            var p=Target(); if(p==null) return;
            double angle=Math.Atan2(p.Y-it.Y,p.X-it.X);
            for(int i=0;i<count;i++)
            {
                double a=angle+(i-(count-1)*.5)*.32;
                Spawn(Kind.Bullet,it.X,it.Y,0,Cos(a)*speed,Sin(a)*speed);
            }
        }

        static void Direct(Item it,Pilot target,float speed)
        {
            it.Lock=target;
            double angle=Math.Atan2((target?.Y??200)-it.Y,(target?.X??120)-it.X);
            it.Vx=Cos(angle)*speed; it.Vy=Sin(angle)*speed;
        }

        void Satellite(Item boss,int index)
        {
            var sat=Spawn(Kind.Satellite,boss.X,boss.Y,1);
            sat.Parent=boss; sat.Index=index; sat.Lock=Target();
            sat.Age=rng.Next(61);
        }

        void Child(Item it)
        {
            int age=it.Age;
            switch(it.Type)
            {
                case 1:
                    if(it.Parent.Dead){it.Dead=true;return;}
                    it.X=it.Parent.X+40*Sin(age*Math.PI/30);
                    it.Y=it.Parent.Y+40*Cos(age*Math.PI/30);
                    int interval=Math.Max(8,(10-(Difficulty>>5))*7/2);
                    if(age%interval==0 && it.Index*32<Difficulty && it.Y>0 && it.Lock!=null &&
                        it.Lock.Active && !it.Close(it.Lock.X,it.Lock.Y,24))
                        Direct(Spawn(Kind.Bullet,it.X,it.Y),it.Lock,2);
                    break;
                case 3:
                    if(age==31 && it.Index==1) Direct(it,it.Lock,2.5f);
                    if(age>30) it.Vx+=.5f*Cos(age*Math.PI/15);
                    break;
                case 4:
                    if(age<=150)
                    {
                        double a=(it.Parent.Age-80+it.Index*24)*Math.PI/30;
                        it.X=it.Parent.X+40*Sin(a);
                        it.Y=it.Parent.Y+40*Cos(a);
                        return;
                    }
                    if(age==151) Direct(it,Target(),2.5f);
                    if(age>350) it.Dead=true;
                    break;
                case 5:
                    if(it.Index==0 && it.Y<30)
                    {
                        Direct(it,it.Lock,3);
                        it.Vy=0; it.Index=1;
                    }
                    if(it.Index==1) it.Vy+=.1f;
                    break;
            }
        }

        // Movement curves are estimates. Event timing comes from the stage files.
        void Enemy(Item it)
        {
            int t=it.Age;
            if(Stage.Number==1 && it.Type==0)
            {
                if(it.Hits==0 && (it.Y>it.Lock.Y || (it.Lock.X-it.X)*it.Vx<0))
                {
                    it.Hits=it.Vx<0?2:1;
                    it.Start=-.25f*it.Vx;
                }
                if(it.Hits!=0) it.Vx+=it.Start;
                it.X+=it.Vx; it.Y+=it.Vy;
                return;
            }
            float dir=it.Vx;
            switch(it.Type)
            {
                case 0:
                    if(Stage.Number==4){ it.Y+=1.35f; it.X=it.Start+18*Sin(t*.05); break; }
                    it.X=it.Start+dir*(t*1.25f+Math.Max(0,t-100)*.3f);
                    it.Y=112-122*Cos(t*.017);
                    break;
                case 1:
                    it.X=it.Start+dir*(t*1.48f+18*Sin(t*.045));
                    it.Y=128-138*Cos(Math.Min(Math.PI*1.32,t*.023));
                    break;
                case 2:
                    it.X=it.Start+dir*(t*.85f+36*Sin(t*.032));
                    it.Y=t*1.15f-6;
                    break;
                case 3:
                    it.X=it.Start+22*Sin(.068*t+it.Index*.45);
                    it.Y+=1.65f;
                    break;
                case 4:
                    it.X=it.Start+(it.Target-it.Start)*Math.Min(1,t/85f)+dir*38*Sin(.06*t);
                    it.Y=t*1.05f;
                    break;
                case 5:
                    it.X=it.Start+(it.Target-it.Start)*Math.Min(1,t/100f);
                    it.Y=t*1.3f-14;
                    break;
                case 6:
                    it.X=it.Start+dir*(t+32*Sin(t*.06));
                    it.Y=t-10+it.Index*8;
                    break;
                case 7:
                    it.X=120-dir*94*Cos(t*.026);
                    it.Y=Math.Min(108f,-10f+t*1.5f)+(t>72?32*Sin((t-72)*.054):0f)+(t>250?(t-250)*1.8f:0f);
                    break;
                case 8:
                    it.X=it.Start+32*Sin(t*.05+it.Index);
                    it.Y+=1.9f;
                    break;
                case 9:
                    it.X=it.Start+dir*t*1.25f;
                    it.Y=t*.96f+34*Cos(.07*t);
                    break;
            }
            if((t==75 || (Enraged && t==45)) && Difficulty>(it.Type==0?50:it.Type*2)+32*it.Index &&
               it.X>0 && it.X<240 && it.Y>0 && it.Y<240)
            {
                Pilot p=Target();
                if(p!=null && !it.Close(p.X,p.Y,24))
                {
                    double a=Math.Atan2(p.Y-it.Y,p.X-it.X);
                    Spawn(Kind.Bullet,it.X,it.Y,0,Cos(a)*1.25f,Sin(a)*1.25f);
                }
            }
        }

        void Boss(Item it)
        {
            int t=it.Age-(it.Type==0?92:it.Type==4?60:80);
            if(t<0){it.Y+=1; return;}
            int d=Difficulty;
            switch(it.Type)
            {
                case 0:
                    it.Y=60;
                    if(t%15==0 && Items.FindAll(o=>o.K==Kind.Satellite && !o.Dead).Count<5)
                        Satellite(it,t%75/15);
                    break;
                case 1:
                    it.X=30+Math.Abs((90+t*1.5f)%360-180);
                    it.Y=80-40*Cos(t*Math.PI/30);
                    int period=Math.Max(4,(400-d)/24);
                    if(t%period==period/2)
                        Direct(Spawn(Kind.Satellite,rng.Next(30,211),rng.Next(40,121),2),Target(),2);
                    if(t%Math.Max(15,300-d)==0) Aim(it,1,2);
                    break;
                case 2:
                    it.X=120+90*Sin(t*Math.PI/45);
                    it.Y=30+Math.Abs((130+t*1.5f)%240-120);
                    if(t%Math.Max(12,(400-d)/4)==5)
                    {
                        int selected=rng.Next(4);
                        var target=Target();
                        for(int j=0;j<4;j++)
                        {
                            var child=Spawn(Kind.Satellite,24+60*j,-20,3,0,2.5f);
                            child.Index=j==selected?1:0; child.Lock=target;
                        }
                    }
                    break;
                case 3:
                    it.X+=6*Sin(t*Math.PI/300);
                    if(it.X>260) it.X-=280;
                    if(it.X< -20) it.X+=280;
                    it.Y=80-40*Cos(t*Math.PI/150);
                    if(t%Math.Max(8,(400-d)/15)==0 && Items.FindAll(o=>o.K==Kind.Satellite && !o.Dead).Count<5)
                    {
                        var child=Spawn(Kind.Satellite,it.X,it.Y,4);
                        child.Parent=it; child.Index=it.Index++%5;
                    }
                    break;
                case 4:
                    it.X=120+90*Sin(t*Math.PI/60);
                    it.Y=110-90*Cos(t*Math.PI/60);
                    if(t%Math.Max(12,(310-d)*2/9)==5)
                    {
                        var child=Spawn(Kind.Satellite,rng.Next(0,240),200,5);
                        Direct(child,Target(),1); child.Vy=-3;
                    }
                    if(t%60==0) Aim(it,1,2);
                    break;
            }
        }

        void Advance(Item it)
        {
            switch(it.K)
            {
                case Kind.Enemy: Enemy(it); break;
                case Kind.Satellite: Child(it); break;
                case Kind.Boss: Boss(it); return;
                case Kind.Ground:
                    if(it.Age==110 || it.Age==260) Aim(it,1,1.08f);
                    break;
                case Kind.Bell:
                    if(it.X<9 || it.X>231) it.Vx=it.X<9?Math.Abs(it.Vx):-Math.Abs(it.Vx);
                    it.Vy=Math.Min(1.4f,it.Vy+.06f);
                    break;
                case Kind.Egg:
                    if(it.X<12 || it.X>228) it.Vx=it.X<12?Math.Abs(it.Vx):-Math.Abs(it.Vx);
                    break;
                case Kind.Bomb:
                    if(it.Age>24){ it.Dead=true; Spawn(Kind.Burst,it.X,it.Y,1); }
                    break;
                case Kind.Burst: it.Dead=it.Age>=16; break;
                case Kind.Points: it.Dead=it.Age>=40; break;
            }
            if(it.K!=Kind.Enemy){it.X+=it.Vx; it.Y+=it.Vy;}
            if(it.K==Kind.Bell && it.Y<6){it.Y=6; it.Vy=Math.Abs(it.Vy);}
            if(it.K==Kind.Satellite && (it.Type==1 || it.Type==4 && it.Age<=150)) return;
            if(it.X < -40 || it.X>280 || it.Y< -50 || it.Y>258 || it.Age>1500)
            {
                if(it.K==Kind.Bell && it.Type!=5) Chain=0;
                it.Dead=true;
            }
        }

        // FUN_00538084 -> FUN_00537fa0: 25-kill deterministic ground bonus cycle.
        // Pic_Item clips: 0=Apple (+500), 1=Milk (1UP), 2=3-Way Shot, 3=Peach (+500), 4=Miracle Star (Screen Clear).
        int NextGroundPrizeType(int groundType)
        {
            groundKillCycle=(groundKillCycle+1)%25;
            if(groundKillCycle==0) return 1; // Milk 1UP
            if(groundKillCycle==6 && Array.Exists(Players,p=>p.Active && p.Gun!=3)) return 2; // 3-Way
            if(groundKillCycle==15) return 4; // Miracle Ball (Star)
            return groundType==1 ? 3 : 0; // Mushroom -> Peach, Mole/Bamboo -> Apple
        }

        internal void RingBell(Item bell,int owner,float shotX)
        {
            if(bell.Type==5)
            {
                bell.Dead=true;
                Award(owner,15000); Spawn(Kind.Points,bell.X,bell.Y,4,0,-.4f); return;
            }
            Sound?.Invoke(4);
            bell.Hits++;
            switch(bell.Hits)
            {
                case 5: bell.Type=2; break;
                case 10: bell.Type=1; break;
                case 15: bell.Type=Array.Exists(Players,p=>p.Clone)?0:3; break;
                case 20: bell.Type=Array.Exists(Players,p=>p.Shield>0)?0:4; break;
                case 30: bell.Type=5; break;
                default: bell.Type=0; break;
            }
            bell.Vy=-2.4f; bell.Vx=bell.X<shotX?-.65f:.65f;
        }

        void Hit(Item shot,int end)
        {
            bool bomb=shot.K==Kind.Bomb;
            if(bomb && shot.Age<16) return;
            for(int j=0;j<end;j++)
            {
                var it=Items[j];
                if(it.K==Kind.Satellite && it.Type==5 && it.Y>=110 && it.Index==0) continue;
                if(it.Dead || it.Age==0 || it.Delay>0 || it.K==Kind.Cloud && it.Type!=0) continue;
                if(bomb ? it.K!=Kind.Ground : it.K!=Kind.Enemy && it.K!=Kind.Satellite && it.K!=Kind.Cloud && it.K!=Kind.Bell && it.K!=Kind.Boss && it.K!=Kind.Egg)
                    continue;
                float radius=it.K==Kind.Boss?25:it.K==Kind.Cloud?18:bomb?15:it.K==Kind.Egg?15:(shot.Type==2?16:shot.Type==1?13:10);
                if(it.Y<0 || shot.Y<0 || !it.Close(shot.X,shot.Y,radius)) continue;
                if(it.K==Kind.Egg)
                {
                    if(shot.Life>1) shot.Life--; else shot.Dead=true;
                    it.Dead=true;
                    Spawn(Kind.Burst,it.X,it.Y,0);
                    Sound?.Invoke(9);
                    Award(shot.Owner,500);
                    Spawn(Kind.Points,it.X,it.Y,0,0,-.4f);
                    return;
                }
                if(it.K==Kind.Bell){ shot.Dead=true; RingBell(it,shot.Owner,shot.X); return; }
                if(it.K==Kind.Cloud)
                {
                    shot.Dead=true;
                    if(it.Type==0)
                    {
                        Spawn(Kind.Bell,it.X,it.Y,0,.6f,-1.8f);
                        it.Type=1; Sound?.Invoke(3);
                    }
                    return;
                }
                if(!bomb && shot.Life>1) shot.Life--;
                else shot.Dead=true;
                it.Life-=shot.Type==0?1:2;
                it.Flash=3;
                if(it.Life>0) return;
                it.Dead=true;
                Spawn(Kind.Burst,it.X,it.Y,it.K==Kind.Ground?1:it.K==Kind.Boss?2:0);
                if(it.K==Kind.Boss)
                {
                    bossActive=false;
                    activeMusicTrack=9;
                    Sound?.Invoke(7); Award(shot.Owner,10000);
                    State=Phase.Clear; Time=0; Music?.Invoke(9);
                    foreach(var obj in Items) if(obj.K==Kind.Bullet || obj.K==Kind.Enemy || obj.K==Kind.Satellite) obj.Dead=true;
                }
                else
                {
                    Sound?.Invoke(6); Award(shot.Owner,it.K==Kind.Ground?500:50);
                    if(it.K==Kind.Ground) Spawn(Kind.Prize,it.X,it.Y,NextGroundPrizeType(it.Type),0,.5f);
                }
                return;
            }
        }

        void Contact(Item it,int index)
        {
            var p=Players[index];
            if(it.K==Kind.Prize || it.K==Kind.Rescue || it.K==Kind.Bell || it.K==Kind.Egg)
            {
                float pickRadius=(it.K==Kind.Rescue || it.K==Kind.Egg)?20f:14f;
                if(!it.Close(p.X,p.Y,pickRadius) || (it.K==Kind.Bell && it.Type==5)) return;
                it.Dead=true; Sound?.Invoke(9);
                if(it.K==Kind.Egg)
                {
                    Award(index,500);
                    Spawn(Kind.Points,it.X,it.Y,0,0,-.4f);
                    return;
                }
                if(it.K==Kind.Prize)
                {
                    switch(it.Type)
                    {
                        case 1: // Milk Bottle -> +1UP (FUN_0053aa28)
                            if(p.Stock<10) p.Stock++;
                            Sound?.Invoke(2);
                            if(index==0) Reaction?.Invoke(212);
                            break;
                        case 2: // 3-Way Ship -> Gun = 3
                            p.Gun=3;
                            SyncFlightMusic();
                            if(index==0) Reaction?.Invoke(211);
                            break;
                        case 4: // Miracle Ball (Star) -> Screen-clear (FUN_0053c9ac)
                            Sound?.Invoke(7);
                            for(int m=0,n=Items.Count;m<n;m++)
                            {
                                var obj=Items[m];
                                if(obj.Dead) continue;
                                if(obj.K==Kind.Enemy || obj.K==Kind.Satellite)
                                {
                                    obj.Dead=true;
                                    Spawn(Kind.Burst,obj.X,obj.Y);
                                    Award(index,100);
                                }
                                else if(obj.K==Kind.Bullet) obj.Dead=true;
                            }
                            if(index==0) Reaction?.Invoke(201);
                            break;
                        default: // Apple (0) / Peach (3) -> +500 pts
                            Award(index,500);
                            Spawn(Kind.Points,it.X,it.Y,0,0,-.4f);
                            break;
                    }
                    return;
                }
                if(it.K==Kind.Rescue)
                {
                    p.Arms=2;
                    if(index==0 && Pair) Reaction?.Invoke(201);
                    return;
                }

                if(it.Type!=0)
                {
                    if(index==0) Reaction?.Invoke(it.Type==1?213:it.Type==4?214:201);
                }
                else if(index==0 && Chain==3) Reaction?.Invoke(201);
                switch(it.Type)
                {
                    case 0: Award(index,Bonus[Chain]); Spawn(Kind.Points,it.X,it.Y,Chain,0,-.4f); Chain=Math.Min(3,Chain+1); break;
                    case 1: p.Gun=1; break;
                    case 2: p.Speed++; break;
                    case 3: p.Clone=true; p.Shield=0; break;
                    case 4:
                        p.Shield=16; p.Clone=false;
                        // FUN_0053c1b0 (case 4) -> FUN_00534790: Red Bell spawns 8 bouncing bonus eggs (Layout 10 Pic_Egg)
                        for(int e=0;e<8;e++)
                            Spawn(Kind.Egg,rng.Next(24,217),-16f-e*10f,e,(e&1)==0?2f:-2f,2f);
                        break;
                }
                SyncFlightMusic();
                return;
            }
            if(it.K==Kind.Satellite && it.Type==5 && it.Y>=110 && it.Index==0) return;
            if(Invulnerable || p.Invincible>0 || (it.K!=Kind.Enemy && it.K!=Kind.Satellite && it.K!=Kind.Bullet && it.K!=Kind.Boss)) return;
            float radius=it.K==Kind.Boss?23:it.K==Kind.Enemy?12:7;
            if(!it.Close(p.X,p.Y,radius+(p.Shield>0?12:0))) return;
            if(it.K!=Kind.Boss) it.Dead=true;
            if(p.Shield>0){ p.Shield--; p.Invincible=10; return; }
            if((it.K==Kind.Bullet || it.K==Kind.Enemy) && Math.Abs(it.X-p.X)>4 && p.Arms>0)
            {
                p.Arms--; p.Invincible=24;
                if(p.Arms==0 && !p.AmbulanceUsed)
                {
                    // FUN_0053cc80 + FUN_0053efec: once-per-game Ambulance rescue (Layout 0 Pic_Ambulance + siren SE 13/14)
                    p.AmbulanceUsed=true;
                    float ambX=Math.Max(40f,Math.Min(200f,p.X));
                    var amb=Spawn(Kind.Rescue,ambX,-20f,index,0f,1.5f);
                    amb.Owner=index;
                    Sound?.Invoke(index==0?13:14);
                    if(Pair) Reaction?.Invoke(183);
                }
                if(index==0 && Pair) MiracleCandidate?.Invoke(2);
                return;
            }
            if(Pair) Reaction?.Invoke(index==1?172:171);
            p.HitX=p.X; p.HitY=p.Y; p.HitTicks=32;
            p.Stock--; p.Respawn=65; p.Speed=p.Gun=0; p.Clone=false; p.Arms=2;
            if(index==1){asked=false;waitForLoan=0;}
            Formation=JoinFormation.None; Spawn(Kind.Burst,p.X,p.Y,2); Sound?.Invoke(11);
            SyncFlightMusic();
            if(index==0 && p.Stock<0 && Pair && !RefusedLoan) MiracleCandidate?.Invoke(0);
        }
    }
}
