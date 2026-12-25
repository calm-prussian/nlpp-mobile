using System;
using System.Collections.Generic;

namespace LovePlus.Demo.Bee
{
    // All distances are in playfield pixels. One Step is one combat update,
    // independent of the frame rate used to draw the phone controls.
    internal sealed partial class KungMatch
    {
        internal enum Phase { Ready, Intrusion, Fight, Change, Knockout, Won, Lost }
        internal sealed class Fighter
        {
            internal int X, Lift, Facing, Pose, Stun, Active, Wait, Windup, Height, Reach;
            internal int Jump, JumpStep, Push, Points, MoveIndex=-1;
            internal bool Struck;
            internal Fighter(int x,int facing) { X=x; Facing=facing; }
            internal void Walk(int amount) => X=Math.Max(40,Math.Min(200,X+amount));
            internal void Face(int x) { if(x!=X) Facing=Math.Sign(x-X); }
        }
        internal sealed class Missile
        {
            internal int X, Velocity, Height, Age;
        }
        internal readonly List<Missile> Shots=new List<Missile>();
        internal readonly List<Fighter> Enemies=new List<Fighter>();
        internal Fighter Player {get; private set;}
        internal Fighter AmbushSyaorin {get; private set;}
        internal int Health {get; private set;}
        internal int Rival {get; private set;}
        internal int Stage {get; private set;}
        internal int Score {get; private set;}
        internal int Stock {get; private set;}=2;
        internal int ScoreShift {get; set;}=1; // 1 = normal ((stage*5000)<<1 = stage*10000), 2 = 2x Miracle
        internal int LoopCount {get; private set;}
        internal int IntrusionFlash {get; private set;}
        internal int FireAuraTicks {get; private set;}
        internal int BarrierTicks {get; private set;}
        internal int SparkTicks {get; private set;}
        internal int SparkClip {get; private set;}
        internal int SparkX {get; private set;}
        internal int SparkY {get; private set;}
        internal bool SyaorinDefeated {get; private set;}
        internal bool HasHandedOff {get; private set;}
        internal Phase State {get; private set;}
        internal bool Over=>State==Phase.Won || State==Phase.Lost;
        internal int TimeLeft {get; private set;}
        internal int Tick {get; private set;}
        internal bool Assisted {get; private set;}
        internal Action<int> Sound, Music, Dialogue, MiracleCandidate;
        readonly int girl;
        readonly int personality;
        readonly bool protect;
        readonly Random random;
        int nextLife=30000, cool=450, chance=20, prepare, shotWait;
        int previousDirection, previousButton;
        bool ambushChecked;

        internal KungMatch(int stage,int girl,bool protect,int seed,int initialScore=0,int personality=0)
        {
            if(stage<1 || stage>12 || girl< -1 || girl>2) throw new ArgumentOutOfRangeException();
            this.girl=girl;
            this.personality=Math.Max(0,Math.Min(4,personality));
            this.protect=protect;
            random=new Random(seed);
            Stage=stage;
            if(initialScore>0) Score=initialScore;
            BeginRound();
        }

        internal void StartNextLoop()
        {
            if(State!=Phase.Won) return;
            LoopCount++;
            ambushChecked=false;
            Stage=1;
            BeginRound();
        }

        void BeginRound()
        {
            Player=new Fighter(64,1);
            Enemies.Clear();
            Enemies.Add(new Fighter(176,-1));
            if(Stage==5) Enemies.Add(new Fighter(44,1){Wait=20});
            AmbushSyaorin=null;
            Shots.Clear();
            Rival=Health=8;
            Tick=prepare=previousButton=previousDirection=0;
            SparkTicks=SparkClip=SparkX=SparkY=0;
            shotWait=18;

            // FUN_0072f2d0 + 004fc9dc.c: entering Stage 11 (Blues) in Solo Mode with Score >= 200,000
            // triggers Syaorin's ambush cutscene, knocking out Blues and loading Stage 12 (SYAORIN).
            if(Stage==11 && !ambushChecked)
            {
                ambushChecked=true;
                if(CanTriggerSyaorinIntrusion(Stage,Score,girl>=0))
                {
                    AmbushSyaorin=new Fighter(228,-1){Pose=1};
                    State=Phase.Intrusion;
                    TimeLeft=18;
                    Music?.Invoke(3);
                    return;
                }
            }
            State=Phase.Ready;
            TimeLeft=30;
        }

        internal static bool CanTriggerSyaorinIntrusion(int stage,int score,bool pair) =>
            stage==11 && !pair && score>=200000;

        internal static int NextStage(int current,int score,bool pair) => current+1;

        internal void BoostHandoffFromTouch()
        {
            chance=Math.Min(100,chance+10);
            cool=Math.Max(0,cool-38);
        }

        // Miracle effects (0x4f1410 / 0x4f14e0 / 0x4f1688 / 0x4f1704)
        internal void ApplyMiracleRevive()
        {
            Health=Math.Max(4,Health);
            State=Phase.Fight;
            BarrierTicks=38;
            Sound?.Invoke(9);
        }

        internal void ApplyMiracleFireAura(int steps=38) { FireAuraTicks=Math.Max(FireAuraTicks,steps); Sound?.Invoke(9); }
        internal void ApplyMiracleBarrier(int steps=38) { BarrierTicks=Math.Max(BarrierTicks,steps); Sound?.Invoke(9); }
        internal void ApplyMiracleHealEnemy() { Rival=8; Sound?.Invoke(6); }

        internal void Step(TwinFlight.Pad pad,bool takeBack=false,bool keepPlayer=false)
        {
            if(Over) return;
            if(State==Phase.Intrusion)
            {
                if(IntrusionFlash>0) IntrusionFlash--;
                if(SparkTicks>0) SparkTicks--;
                if(AmbushSyaorin!=null)
                {
                    if(TimeLeft>10)
                    {
                        float u=(18-TimeLeft)/8f;
                        AmbushSyaorin.X=Math.Max(182,AmbushSyaorin.X-7);
                        AmbushSyaorin.Lift=(int)(36f*4f*u*(1f-u));
                        AmbushSyaorin.Pose=TimeLeft<=13?6:(TimeLeft%2==0?5:1);
                    }
                    else if(TimeLeft==10)
                    {
                        AmbushSyaorin.Lift=0;
                        AmbushSyaorin.Pose=6;
                        Enemies[0].Pose=9; // Blues knocked down pose (004fc9dc.c case 2)
                        Enemies[0].Stun=10;
                        Rival=0;
                        IntrusionFlash=3;
                        SparkTicks=5;
                        SparkClip=1;
                        SparkX=Enemies[0].X;
                        SparkY=192;
                        Sound?.Invoke(8);
                        Sound?.Invoke(22);
                        if(girl>=0) Dialogue?.Invoke(181);
                    }
                    else
                    {
                        AmbushSyaorin.Pose=TimeLeft<=5?0:3;
                        Enemies[0].Walk(-4);
                    }
                }
                if(--TimeLeft<=0)
                {
                    IntrusionFlash=0;
                    SparkTicks=0;
                    Stage=12;
                    BeginRound();
                }
                return;
            }
            if(State==Phase.Change)
            {
                if(!Assisted && keepPlayer)
                {
                    cool=225; chance=20; State=Phase.Fight; prepare=0;
                    return;
                }
                bool accepted=Assisted && (takeBack || (pad.Bomb && previousButton!=2));
                previousButton=pad.Bomb?2:pad.Shoot?1:0;
                if(--TimeLeft>0 && !accepted) return;
                if(Assisted && !accepted)
                {
                    Dialogue?.Invoke(41+random.Next(5));
                    cool=30;
                }
                else
                {
                    Assisted=!Assisted;
                    HasHandedOff=true;
                    if(!Assisted) Say(261);
                    else Say(271);
                    cool=225;
                    chance=20;
                }
                State=Phase.Fight;
                prepare=0;
                return;
            }
            if(State==Phase.Ready)
            {
                if(TimeLeft==30)
                {
                    Music?.Invoke(Stage<=5?2:3);
                    if(girl>=0) Say(281);
                }
                if(--TimeLeft==0) State=Phase.Fight;
                return;
            }
            if(State==Phase.Knockout)
            {
                // Each half cell of remaining vitality is counted separately.
                int tally=24-TimeLeft;
                if(Health>0 && tally>=0)
                {
                    if(tally<Health*2) AddScore(1200);
                    else if(Health==8 && tally==16)
                    {
                        // 004fc9dc.c:720 -> ((stageIdx + 1) * 5000) << scoreShift
                        AddScore((Stage*5000)<<ScoreShift);
                        Sound?.Invoke(24);
                    }
                }
                if(--TimeLeft>0) return;
                if(Health==0)
                {
                    if(Stock==0) { State=Phase.Lost; Music?.Invoke(7); return; }
                    Stock--;
                }
                else
                {
                    if(Stage==12) SyaorinDefeated=true;
                    if(Stage>=11) { State=Phase.Won; Music?.Invoke(8); return; }
                    Stage=NextStage(Stage,Score,girl>=0);
                }
                BeginRound();
                return;
            }
            if(FireAuraTicks>0) FireAuraTicks--;
            if(BarrierTicks>0) BarrierTicks--;
            if(SparkTicks>0) SparkTicks--;
            if(girl>=0 && --cool<=0)
            {
                int odds=chance+(Rival<3?30:0)+(girl==1 && Health<3?30:0);
                if(random.Next(100)<odds)
                {
                    State=Phase.Change;
                    TimeLeft=120;
                    previousButton=pad.Bomb?2:0;
                    Say(Assisted?291:271);
                    return;
                }
                chance+=10;
                cool=30;
            }
            Tick++;
            if(girl>=0 && Tick==75 && random.Next(2)==0) MiracleCandidate?.Invoke(1);
            Fighter target=Enemies[0];
            foreach(var foe in Enemies)
                if(Math.Abs(foe.X-Player.X)<Math.Abs(target.X-Player.X)) target=foe;
            Control(pad,target);
            foreach(var foe in Enemies) Opponent(foe);
            Projectiles();
            foreach(var foe in Enemies)
            {
                if(Health==0 || Rival==0) break;
                bool first=Stage<=4 || (Assisted && girl==1);
                if(first) Strike(foe);
                Counter(foe);
                if(!first) Strike(foe);
            }
            if(Health==0)
            {
                if(girl>=0 && Stock==0) MiracleCandidate?.Invoke(0);
                if(Health>0) return; // Saved by Miracle Slot 0!
            }
            if(Health==0 || Rival==0)
            {
                State=Phase.Knockout;
                Shots.Clear();
                TimeLeft=36;
                Sound?.Invoke(8);
                Music?.Invoke(Health>0?5:6);
                if(girl>=0) Say(Health>0?51:171);
            }
        }

        void Say(int group)=>Dialogue?.Invoke(group+random.Next(3));

        // Relative clockwise octants from up. Zero means the stick is centred.
        internal static int Direction(float x,float y,int facing)
        {
            x*=facing;
            float ax=Math.Abs(x),ay=Math.Abs(y);
            if(Math.Max(ax,ay)<.15f) return 0;
            if(ax<ay*.414214f) return y<0?1:5;
            if(ay<ax*.414214f) return x>0?3:7;
            return x>0?(y<0?2:4):(y<0?8:6);
        }

        static readonly int[] Punch={17,18,19,20,21,27,22,24};
        static readonly int[] Kick={7,9,10,11,12,13,14,16};
        static readonly int[] FistY={18,13,17,15,3,14,30,30};
        static readonly int[] FootY={21,27,17,3,3,28,29,28};
        static readonly int[] BasePoints={1000,250,250,450,350,500,1000,1000};
        static readonly int[] Hop={12,26,46,52,46,26,12,0};
        static readonly int[] Leap={8,30,48,62,70,76,76,70,62,48,30,8,0};

        void Control(TwinFlight.Pad pad,Fighter target)
        {
            var p=Player;
            if(p.Jump==0 && p.Active==0 && p.Stun==0) p.Face(target.X);
            int d=Direction(pad.X,pad.Y,p.Facing);
            int button=pad.Shoot?1:pad.Bomb?2:0;
            bool pressed=button!=0 && (button!=previousButton || (d!=0 && d!=previousDirection));
            previousButton=button; previousDirection=d;
            if(p.Stun>0)
            {
                p.Stun--;
                p.Walk(-p.Facing*3);
                p.Lift=Math.Max(0,p.Lift-20);
                if(p.Stun==0) p.Pose=0;
                return;
            }
            if(p.Jump!=0) { AdvanceJump(p); return; }
            if(p.Active>0)
            {
                if(--p.Active==0)
                {
                    p.Walk(-p.Facing*p.Push);
                    p.Push=0; p.Pose=0;
                }
                return;
            }
            if(Assisted)
            {
                d=Decide(target,out button);
                pressed=button!=0;
            }
            else if(pressed && d==0)
            {
                d=3;
            }
            bool airborne=d==1 || d==2 || d==8;
            if(pressed && d!=0)
            {
                int i=d-1;
                p.Pose=button==1?Punch[i]:Kick[i];
                p.Height=button==1?FistY[i]:FootY[i];
                p.Points=d==2 && button==2?300:BasePoints[i];
                p.Reach=d==6?19:16;
                p.Struck=false;
                p.Active=3;
                if(!airborne)
                {
                    int x=p.X;
                    p.Walk(p.Facing*(d<=4?12:d==5?16:20));
                    p.Push=(p.X-x)*p.Facing;
                }
                Sound?.Invoke(11+random.Next(3));
                if(Assisted && random.Next(4)==0) Dialogue?.Invoke(251);
            }
            else if(!airborne)
            {
                p.Pose=d>=4 && d<=6?5:0;
                if(d==3 || d==7)
                {
                    p.Walk((d==3?4:-4)*p.Facing);
                    p.Pose=Tick%2;
                }
            }
            if(airborne)
            {
                p.Jump=d; p.JumpStep=0;
                if(!pressed) p.Pose=d==1?4:3;
                AdvanceJump(p);
            }
        }

        static void AdvanceJump(Fighter p)
        {
            int i=p.JumpStep++;
            var path=p.Jump==2?Leap:Hop;
            p.Lift=path[i];
            if(p.Jump==2) p.Walk(p.Facing*(i==0 || i==12?6:12));
            else if(p.Jump==8) p.Walk(-p.Facing*6);
            if(p.JumpStep==path.Length)
            {
                p.Jump=p.Active=p.Pose=0;
                p.Lift=0;
            }
        }

        void AddScore(int points)
        {
            Score=Math.Min(9999999,Score+points);
            if(Score>=nextLife)
            {
                Stock=Math.Min(12,Stock+1);
                nextLife+=80000;
                Sound?.Invoke(9);
            }
        }

        void Strike(Fighter foe)
        {
            var p=Player;
            if(p.Active==0 || p.Struck || p.Stun>0 || foe.Stun>0) return;
            int dx=(foe.X-p.X)*p.Facing;
            int h=p.Lift+p.Height-foe.Lift;
            if(dx< -3 || dx>p.Reach+11 || h<0 || h>(Stage==1?40:32)) return;
            p.Struck=true;
            int damage=FireAuraTicks>0?2:1;
            Rival=Math.Max(0,Rival-damage);
            SparkTicks=4;
            SparkClip=1;
            SparkX=Math.Max(16,Math.Min(224,(p.X+foe.X)/2+p.Facing*4));
            SparkY=Math.Max(72,Math.Min(220,208-(p.Lift+p.Height)));
            AddScore(p.Points*2*(ScoreShift>1?2:1));
            Stagger(foe,p.Facing);
            Sound?.Invoke(3);
        }

        static void Stagger(Fighter f,int direction)
        {
            f.Stun=4; f.Active=f.Windup=f.Jump=f.Push=0;
            f.Walk(direction*5);
            f.Pose=0;
        }

        void Counter(Fighter foe)
        {
            if(foe.Active==0 || foe.Struck || foe.Stun>0 || Player.Stun>0) return;
            int dx=(Player.X-foe.X)*foe.Facing;
            if(dx< -4 || dx>foe.Reach) return;
            if(Hurt(foe.Height+foe.Lift,foe.Facing)) foe.Struck=true;
        }

        bool Hurt(int height,int direction)
        {
            int h=height-Player.Lift;
            if(protect || BarrierTicks>0 || Player.Stun>0 || h<0 || h>(Player.Pose==5?22:32)) return false;
            Health--;
            SparkTicks=4;
            SparkClip=Stage==8?3:0;
            SparkX=Math.Max(16,Math.Min(224,Player.X-direction*6));
            SparkY=Math.Max(72,Math.Min(220,208-height));
            Stagger(Player,direction);
            Player.Pose=23;
            Sound?.Invoke(5);
            if(girl>=0 && Health==2) MiracleCandidate?.Invoke(2);
            return true;
        }
    }
}
