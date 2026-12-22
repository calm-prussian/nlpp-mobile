using System;
using System.Collections.Generic;

namespace LovePlus.Demo.Bee
{
    // All distances are in playfield pixels. One Step is one combat update,
    // independent of the frame rate used to draw the phone controls.
    internal sealed partial class KungMatch
    {
        internal enum Phase { Ready, Fight, Change, Knockout, Won, Lost }
        internal sealed class Fighter
        {
            internal int X, Lift, Facing, Pose, Stun, Active, Wait, Windup, Height, Reach;
            internal int Jump, JumpStep, Push, Points;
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
        internal int Health {get; private set;}
        internal int Rival {get; private set;}
        internal int Stage {get; private set;}
        internal int Score {get; private set;}
        internal int Stock {get; private set;}=2;
        internal Phase State {get; private set;}
        internal bool Over=>State==Phase.Won || State==Phase.Lost;
        internal int TimeLeft {get; private set;}
        internal int Tick {get; private set;}
        internal bool Assisted {get; private set;}
        internal Action<int> Sound, Music, Dialogue;
        readonly int girl;
        readonly bool protect;
        readonly Random random;
        int nextLife=30000, cool=450, chance=20, prepare, shotWait;
        int previousDirection, previousButton;
        internal KungMatch(int stage,int girl,bool protect,int seed)
        {
            if(stage<1 || stage>12 || girl< -1 || girl>2) throw new ArgumentOutOfRangeException();
            this.girl=girl;
            this.protect=protect;
            random=new Random(seed);
            Stage=stage;
            BeginRound();
        }

        void BeginRound()
        {
            Player=new Fighter(64,1);
            Enemies.Clear();
            Enemies.Add(new Fighter(176,-1));
            if(Stage==5) Enemies.Add(new Fighter(44,1){Wait=20});
            Shots.Clear();
            Rival=Health=8;
            State=Phase.Ready;
            TimeLeft=30;
            Tick=prepare=previousButton=previousDirection=0;
            shotWait=18;
        }

        internal void Step(TwinFlight.Pad pad,bool takeBack=false)
        {
            if(Over) return;
            if(State==Phase.Change)
            {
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
                    if(!Assisted) Say(261);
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
                        AddScore(Stage*10000);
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
                    if(Stage>=11) { State=Phase.Won; Music?.Invoke(8); return; }
                    Stage=NextStage(Stage,Score,girl>=0);
                }
                BeginRound();
                return;
            }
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
            if(Health==0 || Rival==0)
            {
                State=Phase.Knockout;
                Shots.Clear();
                TimeLeft=36;
                Sound?.Invoke(8);
                Music?.Invoke(Health>0?5:6);
                if(girl>=0) Say(Health>0?81:91);
            }
        }

        internal static int NextStage(int current,int score,bool pair)
            =>current==10 && !pair && score>=200000?12:current+1;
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

        // The player sheet begins at image 54. Coordinates here are relative
        // to the planted foot line, with separate contact heights for each move.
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
                // A fresh button press uses the facing-relative forward move.
                // Keep the raw direction above so centring never repeats a strike.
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

        // Approximate contact for the LPK-only path, which lacks per-pose
        // collision metadata. A long attack can connect only once.
        void Strike(Fighter foe)
        {
            var p=Player;
            if(p.Active==0 || p.Struck || p.Stun>0 || foe.Stun>0) return;
            int dx=(foe.X-p.X)*p.Facing;
            int h=p.Lift+p.Height-foe.Lift;
            if(dx< -3 || dx>p.Reach+11 || h<0 || h>(Stage==1?40:32)) return;
            p.Struck=true;
            Rival--;
            AddScore(p.Points*2);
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
            if(protect || Player.Stun>0 || h<0 || h>(Player.Pose==5?22:32)) return false;
            Health--;
            Stagger(Player,direction);
            Player.Pose=23;
            Sound?.Invoke(5);
            return true;
        }
    }
}
