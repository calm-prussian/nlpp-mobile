using System;

namespace LovePlus.Demo.Bee
{
    internal sealed partial class KungMatch
    {
        // The controller changes, not the fighter. All three use the same
        // movement, attack and recovery rules as touch input, modulated by heroine × 5 personality traits.
        int Decide(Fighter target,out int button)
        {
            button=0;
            bool bold=personality==3 || (girl==1 && personality!=4);
            bool cautious=personality==4 || (girl==2 && personality<=1);
            bool deflectProjectiles=girl==1 || personality==2 || personality==3;
            foreach(var shot in Shots)
            {
                int ahead=(Player.X-shot.X)*Math.Sign(shot.Velocity);
                if(ahead<0 || ahead>(Stage==6?32:40)) continue;
                if(!deflectProjectiles) return shot.Height>22?5:1;
                button=shot.Height>22?2:1;
                return shot.Height>22?7:shot.Height>10?6:5;
            }
            int d=Math.Abs(target.X-Player.X);
            if(prepare>0)
            {
                if(--prepare>0) return 0;
                button=bold?2:cautious?1:random.Next(1,3);
                if(target.Lift>12) return 7;
                if(bold && d>30 && d<72) return 2; // Aggressive forward leap-kick
                return d>38?7:cautious?5:random.Next(3,6);
            }
            if(target.Windup>0 && d<(cautious?30:24)) return cautious?5:7;
            int lead=Health-Rival;
            bool low=Math.Abs(lead)<3 && Health<4;
            if(girl==0)
            {
                if(low) return d<64?(cautious?5:7):2;
                if(d>=32) return (bold || lead>=3 || d>=64)?3:7;
                if(lead<=-3 && random.Next(bold?3:5)==0) return bold?2:7;
            }
            else if(girl==1)
            {
                if(d>=(bold?38:48)) return bold && d>60 && random.Next(3)==0?2:3;
                if(low && !bold && (target.Active>0 || target.Windup>0)) return 0;
            }
            else
            {
                if(lead<=-3) { if(random.Next(6)<(bold?5:3)) return 3; }
                else if(d>=32) return (low || bold)?3:random.Next(1,3);
            }
            prepare=Math.Max(1,(girl==2?5:2)+(cautious?2:bold?-1:0));
            return 0;
        }

        // Texture-local poses, not global layout numbers. The first opponent
        // has a 40px stance. Other enemies use 32px and some carry weapons.
        // Every index is verified < StageSizes[stage-1] and distinct from KungEnemyDownPoses.
        static readonly int[][] Moves={
            new[]{2,3,4}, new[]{9,10,11}, new[]{7,9,14}, new[]{4,7,9},
            new[]{2,3,5}, new[]{2,4,5},   new[]{4,5,6},  new[]{5,6,7},
            new[]{10,5,12}, new[]{4,5,6}, new[]{5,6,7},  new[]{5,6,8}
        };
        static readonly int[][] AttackLeadPoses={
            new[]{6,7,6}, new[]{4,5,5}, new[]{8,10,12}, new[]{6,3,8},
            new[]{4,7,4}, new[]{3,6,6}, new[]{2,3,3},   new[]{2,2,2},
            new[]{9,4,11}, new[]{2,3,3}, new[]{3,4,8},  new[]{4,5,7}
        };
        static readonly int[][] WindupPoses={
            new[]{6,7}, new[]{4,5}, new[]{3,4,5,6}, new[]{2,3},
            new[]{4,7}, new[]{3,6}, new[]{2,3},     new[]{2},
            new[]{2,3}, new[]{2,3}, new[]{2,3},     new[]{2,3}
        };
        static readonly int[][] JumpPoses={
            new[]{5}, new[]{6}, new[]{11}, new[]{5,6,10},
            new[]{1}, new[]{1}, new[]{3},  new[]{4},
            new[]{6,7}, new[]{3}, new[]{4,8}, new[]{4,9}
        };
        static readonly int[] Reach={37,34,41,52,36,50,33,32,44,38,40,39};

        void Opponent(Fighter f)
        {
            int stgIdx=Stage-1;
            if(f.RespawnTicks>0)
            {
                f.RespawnTicks--;
                if(f.RespawnTicks>3)
                {
                    f.Pose=6;
                    return;
                }
                if(f.RespawnTicks==3)
                {
                    f.X=f.RespawnSide<0?40:200;
                    f.Facing=-f.RespawnSide;
                    f.Lift=0;
                    f.Pose=0;
                }
                return;
            }
            if(f.Stun>0)
            {
                f.Stun--;
                f.Walk(-f.Facing*3);
                f.Lift=Math.Max(0,f.Lift-20);
                if(f.Stun==0) f.Wait=random.Next(2,6);
                return;
            }
            if(f.Jump!=0)
            {
                AdvanceJump(f);
                if(f.Jump!=0)
                {
                    var jp=JumpPoses[stgIdx];
                    f.Pose=jp[Math.Min(jp.Length-1,(f.JumpStep*jp.Length)/Math.Max(1,Leap.Length))];
                }
                return;
            }
            if(f.Active>0)
            {
                if(--f.Active==0)
                {
                    f.Pose=0;
                    f.Wait=random.Next(4,10);
                }
                else if(f.Active==2 && f.MoveIndex>=0 && f.MoveIndex<3)
                {
                    f.Pose=Moves[stgIdx][f.MoveIndex];
                }
                return;
            }
            f.Face(Player.X);
            if(f.Windup>0)
            {
                var wp=WindupPoses[stgIdx];
                f.Pose=wp[(Tick+f.Windup)%wp.Length];
                if(--f.Windup!=0) return;
                int roll=random.Next(10);
                int move=Stage==1?(roll<3?0:roll<8?1:2):roll%3;
                f.MoveIndex=move;
                f.Pose=AttackLeadPoses[stgIdx][move];
                f.Height=move==0?29:move==1?19:6;
                f.Reach=Reach[stgIdx];
                f.Struck=false;
                f.Active=3;
                f.Walk(6*f.Facing);
                Sound?.Invoke(3);
                return;
            }
            if(f.Wait>0){f.Wait--;return;}
            int d=Math.Abs(f.X-Player.X);
            if(d>48 && (Stage==2 || Stage==8 || Stage==6) && shotWait<=0)
            {
                if(Shots.Count<(Stage==8?2:1))
                {
                    bool highThrow=random.Next(2)==0;
                    int height=Stage==6?18:highThrow?27:8;
                    Shots.Add(new Missile{X=f.X+f.Facing*10,Height=height,Velocity=f.Facing*(Stage==6?9:6)});
                    f.Pose=Stage==8?(highThrow?3:4):Stage==6?2:(highThrow?7:8);
                    shotWait=Stage==8?12:26;
                    f.Wait=Stage==6?10:5;
                    Sound?.Invoke(6);
                    return;
                }
            }
            if(d>72 && random.Next(24)==0 && Stage!=5)
            {
                f.Pose=JumpPoses[stgIdx][0];
                f.Jump=2; f.JumpStep=0;
                AdvanceJump(f);
                return;
            }
            if(d<16 && Stage!=5 && random.Next(3)==0)
            {
                f.Walk(-f.Facing*6);
                f.Wait=2;
                return;
            }
            if(d<56 && (d<=Reach[stgIdx]+6 || random.Next(4)==0))
            {
                int baseWindup=Stage<=3?4:Stage==5?3:2;
                f.Windup=Math.Max(1,baseWindup-LoopCount);
                f.Pose=WindupPoses[stgIdx][0];
                return;
            }
            int speed=(Stage==5?6:Stage==3 && Rival<4?5:Stage>=9?4:3)+Math.Min(2,LoopCount);
            f.Walk(f.Facing*speed);
            f.Pose=(Tick/2)%2;
        }

        void Projectiles()
        {
            if(shotWait>0) shotWait--;
            for(int i=Shots.Count-1;i>=0;i--)
            {
                var shot=Shots[i];
                shot.Age++;
                if(Stage==6 && shot.Age==7)
                    shot.Velocity=-shot.Velocity; // Meteor hammer retracts back to Chain's hand (FUN_004ef07c)
                shot.X+=shot.Velocity;
                if(shot.X<0 || shot.X>240 || (Stage==6 && (shot.Age>12 || (shot.Age>7 && Enemies.Count>0 && Math.Abs(shot.X-Enemies[0].X)<=10))))
                { Shots.RemoveAt(i); continue; }
                int dx=(shot.X-Player.X)*Player.Facing;
                if(Player.Active>0 && !Player.Struck && dx>=0 && dx<26 &&
                    Math.Abs(shot.Height-Player.Height-Player.Lift)<9)
                {
                    SparkTicks=4;
                    SparkClip=2;
                    SparkX=Math.Max(16,Math.Min(224,shot.X));
                    SparkY=Math.Max(72,Math.Min(220,216-shot.Height));
                    Shots.RemoveAt(i);
                    AddScore(200);
                    Sound?.Invoke(4);
                }
                else if(Math.Abs(dx)<11 && Hurt(shot.Height,Math.Sign(shot.Velocity))) Shots.RemoveAt(i);
            }
        }
    }
}
