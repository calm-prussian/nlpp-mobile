using UnityEngine;
using static LovePlus.Demo.Bee.TwinFlight;

namespace LovePlus.Demo.Bee
{
    public sealed partial class TwinHost
    {
        static readonly Color Navy=new Color32(12,22,42,255), Blue=new Color32(31,171,242,255),
            Red=new Color32(239,79,107,255), Gold=new Color32(255,208,80,255), Mint=new Color32(106,245,196,255);
        static readonly int[][] EnemyLayout = {
            new[]{2,3,4,5,6}, new[]{2,3,4,5,6,7}, new[]{2,3,4,5,6,7},
            new[]{2,3,3,4,5,6,7}, new[]{2,4,5,6,7,8,9,10,11,3}
        };
        GUIStyle label;

        static void Box(Rect box,Color c,Texture texture=null)
        {
            var old=GUI.color; GUI.color=c;
            GUI.DrawTexture(box,texture?texture:Texture2D.whiteTexture);
            GUI.color=old;
        }

        void Text(float x,float y,string value,int size,Color color,float w=240)
        {
            if(label==null) label=new GUIStyle(GUI.skin.label){font=font,alignment=TextAnchor.MiddleCenter,
                clipping=TextClipping.Overflow,padding=new RectOffset(),wordWrap=false};
            label.fontSize=size; label.normal.textColor=color;
            GUI.Label(new Rect(x-w*.5f,y-size,w,size*2),value,label);
        }

        bool Button(float x,float y,float w,string title,bool bright=false)
        {
            var r=new Rect(x-w/2,y-11,w,22);
            Box(new Rect(r.x,r.y+2,w,22),new Color32(0,7,19,240));
            Box(r,bright?Gold:new Color32(50,75,106,255));
            Text(x,y,title,10,bright?Navy:Color.white,w);
            return GUI.Button(r,GUIContent.none,GUIStyle.none);
        }

        static Rect ShrinkRect(Rect r, float s)
        {
            var sz = r.size * s;
            return new Rect(r.center - sz * .5f, sz);
        }

        bool FramePadButton(Rect hit, string symbol, bool forcedDown = false)
        {
            if (Event.current.type == EventType.Repaint)
            {
                bool down = forcedDown || IsPadRectHeld(hit);
                var drawRect = down ? ShrinkRect(hit, .93f) : hit;
                var tex = GetKeyFrameTexture();
                if (tex != null)
                {
                    var old = GUI.color;
                    GUI.color = down ? new Color(1.25f, 1.25f, 1.25f, .86f) : new Color(1f, 1f, 1f, .54f);
                    GUI.DrawTexture(drawRect, tex, ScaleMode.StretchToFill, true);
                    GUI.color = old;
                }
                else
                {
                    Box(drawRect, down ? new Color(.50f, .50f, .50f, .86f) : new Color(.35f, .35f, .35f, .54f), art?.Disc);
                }
                float minDim = Mathf.Min(hit.width, hit.height);
                int fontSize = symbol.Length <= 1
                    ? Mathf.Clamp(Mathf.RoundToInt(minDim * .46f), 11, 20)
                    : Mathf.Clamp(Mathf.RoundToInt(minDim * .31f), 8, 12);
                var textColor = down ? Color.white : new Color(1f, 1f, 1f, .84f);
                Text(drawRect.center.x, drawRect.center.y, symbol, fontSize, textColor, drawRect.width);
            }
            return GUI.Button(hit, GUIContent.none, GUIStyle.none);
        }

        void DrawVirtualController(bool menuMode)
        {
            var saved = GUI.matrix;
            if (!PortraitLayout)
            {
                float s = LandscapeUiScale(Screen.width, Screen.height);
                GUI.matrix = Matrix4x4.TRS(new Vector3(Screen.width * .5f, Screen.height * .5f, 0), Quaternion.identity, new Vector3(s, s, 1));
            }
            GetTopLeftHudRects240(out var rHudExit, out var rHudPause);
            string exitLbl = (testing && (InRound || previewIntro)) ? "选关" : "退出";
            bool hitTopExit = FramePadButton(rHudExit, exitLbl);
            bool hitTopPause = ShowPauseOverlayButton && FramePadButton(rHudPause, "暂停");

            GetPadRects(out var rLeft, out var rRight, out var rUp, out var rDown, out var rA, out var rB, out _);
            bool twinLoanPrompt = !kung && InRound && !paused && !Over && game != null && game.LoanTime > 0;
            bool arcadeUnplugged = InRound && Vertical && companion?.State?.Unplugged == true;
            bool activePlay = !menuMode && InRound && !paused && !Over && !twinLoanPrompt && !arcadeUnplugged;
            bool hitLeft = FramePadButton(rLeft, "←", activePlay && pad.X < -.35f);
            bool hitRight = FramePadButton(rRight, "→", activePlay && pad.X > .35f);
            bool hitUp = FramePadButton(rUp, "↑", activePlay && pad.Y < -.35f);
            bool hitDown = FramePadButton(rDown, "↓", activePlay && pad.Y > .35f);
            bool hitA = FramePadButton(rA, "A", activePlay && pad.Bomb);
            bool hitB = FramePadButton(rB, "B", activePlay && pad.Shoot);
            GUI.matrix = saved;

            if (hitTopExit) { HandleOverlayExitClick(); return; }
            if (hitTopPause) { Pause(!paused); return; }

            if (arcadeUnplugged)
            {
                if (hitA || hitB) CompleteUnpluggedRoundAndExit();
                return;
            }
            if (twinLoanPrompt)
            {
                if (hitUp || hitDown) twinLoanCursor = 1 - twinLoanCursor;
                if (hitA) GivePlane(twinLoanCursor == 0);
                else if (hitB) GivePlane(false);
                return;
            }

            if (activePlay)
            {
                // Original 3DS 2P borrow (FUN_0053af98:817): pressing A/START when 1P has 0 lives left borrows a plane from 2P
                if (!kung && hitA && game != null && game.Pair && game.Players[0].Stock < 0 && game.Players[1].Stock > 0)
                    game.Borrow(0);
                return;
            }
            if (Over && ranking && rank > 0)
            {
                if (hitLeft) { initialCursorSlot = (initialCursorSlot + 2) % 3; ResetPostGameRankingIdleTimer(); }
                if (hitRight) { initialCursorSlot = (initialCursorSlot + 1) % 3; ResetPostGameRankingIdleTimer(); }
                if (hitUp) { CycleInitial(initialCursorSlot, -1); ResetPostGameRankingIdleTimer(); }
                if (hitDown) { CycleInitial(initialCursorSlot, 1); ResetPostGameRankingIdleTimer(); }
                if (kung && (hitA || hitB) && kungOverHold30 >= 85f) { FinishPostGameRanking(); return; }
                if (!kung && (hitA || hitB) && twinOverHoldReady) { FinishPostGameRanking(); return; }
                return;
            }
            if (!InRound)
            {
                if (hitA && error == null && art != null) Next();
                else if (hitB)
                {
                    if (page > 0)
                    {
                        page--;
                        if (page < TitlePageIndex) sound?.StopMusic();
                    }
                    else if (testing && previewIntro) ResetTest();
                    else Exit();
                }
                return;
            }
            if (paused)
            {
                if (hitA || hitB) Pause(false);
                return;
            }
            if (Over)
            {
                if (kung)
                {
                    if (hitA || hitB)
                    {
                        if (!ranking)
                        {
                            ranking = true;
                            kungOverHold30 = Mathf.Max(kungOverHold30, 80f);
                        }
                        else if (kungOverHold30 >= 85f)
                        {
                            FinishPostGameRanking();
                        }
                    }
                    return;
                }
                if (hitA || hitB)
                {
                    if (!ranking && twinOverTick60 >= 72f)
                    {
                        ranking = true;
                        twinOverTick60 = Mathf.Max(twinOverTick60, 188f);
                    }
                    else if (ranking && twinOverHoldReady)
                    {
                        FinishPostGameRanking();
                    }
                }
            }
        }

        bool twinOverHoldReady => twinOverTick60 >= 194f;

        // Exact 16x16 Pic_Count score digits at (220 - i * 15, 20) in [0..240, 0..240] CRT coordinates (FUN_0053ca68)
        void DrawTwinScoreDigitsCrt(int score)
        {
            var sheet = art?.Get(133, 30);
            string s = Mathf.Clamp(score, 0, 99999999).ToString();
            if (!sheet)
            {
                ArcadeTextCrt(220f, 20f, s, align: 2);
                return;
            }
            for (int i = 0; i < s.Length && i < 8; i++)
            {
                int digit = s[s.Length - 1 - i] - '0';
                if (digit < 0 || digit > 9) continue;
                int col = digit % 4, row = digit / 4;
                float u = col * .25f;
                float v = 1f - (row + 1) * .25f;
                float cx = 220f - i * 15f;
                GUI.DrawTextureWithTexCoords(new Rect(cx - 8f, 20f - 8f, 16f, 16f), sheet, new Rect(u, v, .25f, .25f));
            }
        }

        // Authentic in-CRT HUD: Pic_Score at (50, 20) (FUN_005386c4), Pic_Count at (220 - i*15, 20) (FUN_0053ca68),
        // and Pic_Stock at (20 + k*15, 220) / (220 - k*15, 220) (FUN_0053c084)
        void DrawTwinInScreenHud(bool showStocks = true)
        {
            if (Event.current.type != EventType.Repaint) return;
            art.Sprite(25, 50f, 20f);
            DrawTwinScoreDigitsCrt(game.TeamScore);

            if (!showStocks) return;
            int p0Lives = Mathf.Clamp(game.Players[0].Stock, 0, 10);
            for (int k = 0; k < p0Lives; k++)
                art.Sprite(28, 20f + k * 15f, 220f);
            if (game.Pair && game.Players.Length > 1)
            {
                int p1Lives = Mathf.Clamp(game.Players[1].Stock, 0, 10);
                for (int k = 0; k < p1Lives; k++)
                    art.Sprite(28, 220f - k * 15f, 220f);
            }
        }

        // Authentic ground bomb crosshair PIc_Sight (Layout 27) 72px ahead of plane when arms > 0 (FUN_0053af98:721 + FUN_005405c8:65)
        void DrawBombSight(Pilot p)
        {
            if (!p.Active || p.Arms <= 0 || p.SpawnY > 205f) return;
            float sx = p.X, sy = p.Y - 72f;
            if (sy < 8f) return;
            art.Sprite(27, sx, sy, game.Tick);
        }

        void Plane(Pilot p,int index)
        {
            if(!p.Active)
            {
                // Mid-round death electrocution animation (Layouts 23/24 Clip 1 [10..42]: yellow flash <-> skeleton, FUN_0053aa28:514)
                if(p.HitTicks>0)
                    art.Sprite(23+index,p.HitX,p.HitY,32-p.HitTicks,1);
                return;
            }
            float drawY=Mathf.Max(p.Y,p.SpawnY);
            if(p.Clone && p.SpawnY<=204.5f)
            {
                // Authentic Pic_Double shadow Bunshin clone sprites (Layout 20 for TwinBee, Layout 22 for WinBee, FUN_0053c1b0:447)
                int doubleLayout=index==0?20:22;
                for(int i=2;i>=1;i--)
                {
                    int k=(game.Tick+32-10*i)%32;
                    art.Sprite(doubleLayout,p.TrailX[k],p.TrailY[k],0);
                }
            }
            // Authentic high-frequency spawn & Miracle invincibility blink (FUN_0053bb64:48)
            if((p.SpawnTicks>0 || p.Invincible>0) && (game.Tick&2)!=0) return;
            if(p.Shield>0) art.Sprite(index==0?19:21,p.X,drawY,game.Tick);

            // Authentic arm offsets (p.X ∓ 14, drawY - 5) + Clip 1 bomb-throw glove swing (FUN_0053af98:653-660 + FUN_0053ab90)
            int maxCool=p.Arms>1?15:24;
            int swingElapsed=p.BombCool>0 ? Mathf.Clamp((maxCool-p.BombCool)*2,0,27) : 0;
            if(p.Arms>0)
            {
                bool swingL=p.BombCool>0 && (p.Arms==1 || p.BombArm==0);
                art.Sprite(1,p.X-14f,drawY-5f,swingL?swingElapsed:0,swingL?1:0);
            }
            if(p.Arms>1)
            {
                bool swingR=p.BombCool>0 && p.BombArm==1;
                art.Sprite(2,p.X+14f,drawY-5f,swingR?swingElapsed:0,swingR?1:0);
            }
            art.Sprite(23+index,p.X,drawY,0,0);

            // Miracle buff emblem Pic_Miracle_Obj (Layout 18, 133/051) 16px above plane (FUN_0052f524)
            bool showMiracleObj=(index==0 && p.Invincible>150) ||
                (companion?.State!=null && companion.State.BannerTicks>0 && !companion.State.LastMiracleWasPrank);
            if(showMiracleObj)
                art.Sprite(18,p.X,drawY-16f,12,0);
        }

        void DrawItem(Item it)
        {
            float x=it.X,y=it.Y;
            int t=it.Age, level=game.Stage.Number;
            if(it.Flash>0) GUI.color=new Color(1,.5f,.5f,1);
            switch(it.K)
            {
                case Kind.Boss: art.Sprite(0,x,y,t,0,126+level); break;
                case Kind.Enemy: art.Sprite(EnemyLayout[level-1][it.Type],x,y,t,it.Hits,126+level,1f,forceLoop:true); break;
                case Kind.Satellite:
                    int clip=level==5?(it.Index==1?2:y<110?1:0):level==4 && t>150?1:0;
                    art.Sprite(1,x,y,t,clip,126+level,1f,forceLoop:true);
                    break;
                case Kind.Ground:
                    int gPeriod=it.Type==0?90:it.Type==1?60:75;
                    int gt=t%gPeriod;
                    int gClip=gt<(gPeriod-18)?1:0;
                    art.Sprite(15-it.Type,x,y,gt,gClip);
                    break;
                case Kind.Cloud: art.Sprite(7,x,y,t); break;
                case Kind.Bell: art.Sprite(3,x,y,t,it.Type); break;
                case Kind.Bomb: art.Sprite(11,x,y,t); break; // Layout 11 (133/036) bomb orb (FUN_0053701c)
                case Kind.Prize: art.Sprite(16,x,y,t,it.Type); break;
                case Kind.Egg: art.Sprite(10,x,y,t,0,133,1f,forceLoop:true); break;
                case Kind.Bullet:
                    if(it.Type!=0) art.Sprite(1,x,y,t,0,126+level,.58f,forceLoop:true);
                    else art.Sprite(11,x,y,t);
                    break;
                case Kind.Shot:
                    if(it.Type==2)
                    {
                        // 2P Side-by-side Fiery Phoenix Wave (Layout 6 Pic_Bullet01, 16x32, FUN_00533edc param_2 == 2)
                        if(it.Index==0) art.Sprite(6,x,y,t,0,133,1f,forceLoop:true);
                    }
                    else if(it.Type==1)
                    {
                        // White Bell Twin Cannon (Layout 29 Pic_W_Shot01, FUN_00533edc param_2 == 1)
                        art.Sprite(29,x,y,t);
                    }
                    else
                    {
                        art.Sprite(26,x,y,t);
                    }
                    break;
                case Kind.Rescue: art.Sprite(0,x,y,t,0,133,1f,forceLoop:true); break;
                case Kind.Burst:
                    if(it.Type==1)
                    {
                        // Ground bomb / turret mushroom-cloud 2-frame explosion (Layout 5 Pic_Bomb, 133/027, FUN_0053f858 + FUN_0053f7ac)
                        var bTex=art.Get(133,27);
                        if(bTex)
                            GUI.DrawTextureWithTexCoords(new Rect(x-16f,y-16f,32f,32f),bTex,new Rect(t<8?0f:.5f,0f,.5f,1f));
                    }
                    else if(it.Type==2)
                    {
                        // Boss / Player 2-step 64x64 firework explosion (Layout 9 Pic_Destroy: Clip 1 -> Clip 0)
                        art.Sprite(9,x,y,0,t<8?1:0,133,1f);
                    }
                    else
                    {
                        // Air enemy 2-step explosion (Layout 9 Pic_Destroy: Clip 2 -> Clip 1, FUN_0053f858 + FUN_0053f7ac)
                        art.Sprite(9,x,y,0,t<8?2:1,133,1f);
                    }
                    break;
                case Kind.Points:
                    GUI.DrawTextureWithTexCoords(new Rect(x-32,y-16,64,32),art.Get(133,26),
                        new Rect(it.Type%4*.25f,it.Type<4?.5f:0,.25f,.5f));
                    break;
            }
            GUI.color=Color.white;
        }

        static readonly string[] TestLooks={"基础造型","试穿一","试穿二","试穿三"};

        void TestSetup()
        {
            Text(0,22,kung?"功夫测试":"兵蜂测试",17,Gold);
            Text(0,44,"无需解锁，不影响恋爱存档和排行榜",10,Mint);
            Text(-155,79,"搭档",12,Color.white);
            for(int i=0;i<4;i++)
                if(Button(-84+i*75,79,68,TestPilots[i],partner==i-1)) partner=i-1;
            Text(-155,115,"起始关卡",12,Color.white);
            int count=kung?12:5;
            float spacing=300f/count;
            for(int i=1;i<=count;i++)
                if(Button(-121+(i-.5f)*spacing,115,spacing-3,i.ToString(),firstStage==i)) firstStage=i;
            Text(-155,151,"无敌模式",12,Color.white);
            if(Button(-84,151,68,protect?"开启":"关闭",protect)) protect=!protect;
            Text(74,151,kung?"所控拳手免伤":partner<0?"开启后玩家免伤":"开启后双方飞机免伤",10,Mint);
            if(partner>=0)
            {
                Text(-155,181,"试穿",12,Color.white);
                for(int i=0;i<TestLooks.Length;i++)
                    if(Button(-84+i*75,181,68,TestLooks[i],testLook==i)) testLook=i;
            }
            else Text(0,178,kung?"单按 B 前拳、A 前踢    配合方向变招    斜上长跳":"左侧移动    B 射击    A 投弹    暂停可重新选关",10,Color.white);
            if(Button(-85,214,125,"返回调试菜单")) Exit();
            else if(Button(85,214,125,"开始测试",true)) Next();
        }

        static Rect AnswerRect(int i)=>new Rect(-120,278+39*i,240,32);

        void PortraitPanel()
        {
            companion?.DrawPortraitBox(new Rect(-150,240,300,206),font);
            if(companion!=null && !paused && !Over)
            {
                if(Button(116,254,58,companion.FocusPartner?"回看街机":"转头看她",companion.FocusPartner))
                    companion.ToggleFocusPartner();
                if(SystemInfo.supportsGyroscope && Button(116,279,58,companion.GyroEnabled?"陀螺仪:开":"陀螺仪:关",companion.GyroEnabled))
                    companion.ToggleGyro();
                if(SystemInfo.supportsGyroscope && companion.GyroEnabled && Button(116,304,58,"视角归零"))
                    companion.RecenterGyro();
            }
        }

        void BeeHud()
        {
            Box(new Rect(-150,0,300,16),new Color(0,0,0,.70f));
            var stockTex=art?.Get(133,65);
            if(stockTex) GUI.DrawTexture(new Rect(-144,1,14,14),stockTex,ScaleMode.ScaleToFit);
            Text(-98,8,"1P × "+Mathf.Max(0,game.Players[0].Stock),10,Mint);
            Text(0,8,game.TeamScore.ToString("D8"),11,Color.white);
            Text(97,8,NameOfPartner+" × "+Mathf.Max(0,game.Players[1].Stock),10,Gold);
            string stgLabel=game.LoopCount>0?$"L{game.LoopCount+1}-S{game.Stage.Number}":"S"+game.Stage.Number;
            Text(-132,31,stgLabel,10,Gold);
            if(game.Formation!=JoinFormation.None)
                Text(118,31,game.Formation==JoinFormation.SideBySide?"火鸟合体":"星弹合体",9,Gold);
            if(protect) Text(-135,51,"无敌",9,Mint);
            if(testing && testWarning!=null) Text(0,31,testWarning,9,Gold);
            if(!paused && !Over && testing && companion?.Ready==true && companion.HasDialogueBackend && !companion.Chat.Asking &&
               game.LoanTime==0 && game.State==Phase.Flying)
            {
                if(Button(-111,254,64,"问答测试")) companion.TryAskQuestion(true);
                if(Button(-111,279,64,"奇迹测试")) OnTwinMiracleCandidate(1);
            }
        }

        void CompanionCaption()
        {
            var sp=companion?.Speaking;
            if(!string.IsNullOrEmpty(sp?.Text))
            {
                Box(new Rect(-148,399,296,45),new Color(.04f,.09f,.18f,.88f));
                Text(-119,410,NameOfPartner,10,Mint);
                Text(0,428,sp.Text,Mathf.Clamp(274/Mathf.Max(1,sp.Text.Length),8,12),Color.white,288);
            }
            if(!companion?.HasDialogueBackend==true && companion?.Ready==true) Text(0,564,"当前资源未能读出互动脚本",9,Gold);
            if(!paused && !Over && companion?.Chat?.Asking==true && sp?.Options.Length==3)
            {
                for(int i=0;i<3;i++)
                {
                    var r=AnswerRect(i);
                    companion.DrawChoicePlate(r,i==0);
                    Text(-105,r.center.y,(i+1).ToString(),11,Mint);
                    Text(3,r.center.y,sp.Options[i],11,Color.white,200);
                    if(GUI.Button(r,GUIContent.none,GUIStyle.none)) {companion.ReplyQuestion(i);break;}
                }
                Box(new Rect(-120,393,240f*companion.Chat.AnswerTicks/135,3),Blue);
            }
        }

        // Exact 16 (cx, cy) centers of 60x60 black spiral-wipe cells from FUN_0053d758 (0x53d758..0x53d808)
        static readonly Vector2[] TwinSpiralWipeCenters = {
            new Vector2(150f, 150f), new Vector2(150f,  90f), new Vector2( 90f,  90f), new Vector2( 90f, 150f),
            new Vector2( 90f, 210f), new Vector2(150f, 210f), new Vector2(210f, 210f), new Vector2(210f, 150f),
            new Vector2(210f,  90f), new Vector2(210f,  30f), new Vector2(150f,  30f), new Vector2( 90f,  30f),
            new Vector2( 30f,  30f), new Vector2( 30f,  90f), new Vector2( 30f, 150f), new Vector2( 30f, 210f)
        };

        static void DrawTwinSpiralWipeCrt(int tileCount)
        {
            int count = Mathf.Clamp(tileCount, 0, TwinSpiralWipeCenters.Length);
            for (int i = 0; i < count; i++)
            {
                var c = TwinSpiralWipeCenters[i];
                Box(new Rect(c.x - 30f, c.y - 30f, 60f, 60f), Color.black);
            }
        }

        // Authentic inter-stage screen (FUN_00531650): STAGE 2..5 / HI SCORE / SCORE / REST in 8x8 arcade pixel font
        void DrawTwinInterStageCrt(int nextStageNumber)
        {
            Box(new Rect(0, 0, 240, 240), Color.black);
            ArcadeTextCrt(100f, 70f, "STAGE " + Mathf.Clamp(nextStageNumber, 2, 5));
            ArcadeTextCrt(40f, 100f, "HI SCORE");
            ArcadeTextCrt(190f, 100f, Mathf.Max(bestTwinScore, game.TeamScore).ToString(), align: 2);
            ArcadeTextCrt(62f, 130f, "SCORE");
            ArcadeTextCrt(190f, 130f, game.TeamScore.ToString(), align: 2);
            ArcadeTextCrt(70f, 160f, "REST");
            ArcadeTextCrt(135f, 160f, Mathf.Max(0, game.Players[0].Stock).ToString());
        }

        int GetTwinCabinetClip()
        {
            if (companion?.State != null && (companion.State.Chanting || companion.State.BannerTicks > 0))
                return 2;
            if (game != null && (game.Players[0].Invincible > 150 || game.Enraged))
                return 2;
            if (twinLampPulse30 > 0f)
                return 2;
            return 0; // Clip 0 renders Pic_gradation01 CRT bezel shadow + normal side tubes (FUN_0052f3b4)
        }

        void DrawTwinCabinetFrame()
        {
            art?.Sprite(0, 0f, 120f, (int)twinVisual30, GetTwinCabinetClip(), 126);
        }

        void DrawTwinPlayfieldMapAndEntities(bool hideHostiles)
        {
            art.Map(game.Stage, game.Tick);
            for (int layer = 0; layer < 2; layer++)
            foreach (var it in game.Items)
            {
                if (it.Delay > 0 || it.Age == 0 || it.Dead) continue;
                if (hideHostiles && (it.K == Kind.Enemy || it.K == Kind.Satellite || it.K == Kind.Boss ||
                    it.K == Kind.Bullet || it.K == Kind.Bell || it.K == Kind.Prize || it.K == Kind.Rescue || it.K == Kind.Egg || it.K == Kind.Points))
                    continue;
                bool low = it.K == Kind.Ground || it.K == Kind.Cloud || it.K == Kind.Prize;
                if (low == (layer == 0)) DrawItem(it);
            }
        }

        void Playfield()
        {
            // Powered-off CRT when girlfriend pulls the cabinet plug during prank (FUN_005049d0 / FUN_00504eec)
            if (Vertical && companion?.State?.Unplugged == true)
            {
                Box(new Rect(-120, 0, 240, 240), Color.black);
                DrawTwinCabinetFrame();
                if (GUI.Button(new Rect(-120, 0, 240, 240), GUIContent.none, GUIStyle.none) && !IsPointerOverUgui(-1))
                    CompleteUnpluggedRoundAndExit();
                return;
            }

            // Authentic CRT SCORE RANKING screen (FUN_0050225c)
            if (Over && ranking)
            {
                Box(new Rect(-120, 0, 240, 240), Color.black);
                GUI.BeginGroup(new Rect(-120, 0, 240, 240));
                try { DrawKungRankingScreenCrt(); }
                finally { GUI.EndGroup(); }
                DrawTwinCabinetFrame();
                if (twinOverHoldReady && GUI.Button(new Rect(-120, 0, 240, 240), GUIContent.none, GUIStyle.none) && !IsPointerOverUgui(-1))
                    FinishPostGameRanking();
                return;
            }

            // Authentic Game Over / All Clear sequence (FUN_00537e18 case 2/4 -> case 5 -> case 6):
            // [0..32) Player Clip 1 electrocution -> [32..64) 16-tile spiral black wipe (SCORE on top) -> [64..184) centered 133/037 "GAME OVER"
            if (Over)
            {
                Box(new Rect(-120, 0, 240, 240), Color.black);
                GUI.BeginGroup(new Rect(-120, 0, 240, 240));
                try
                {
                    if (twinOverTick60 < 32f)
                    {
                        DrawTwinPlayfieldMapAndEntities(hideHostiles: false);
                        int electroFrame = Mathf.Clamp((int)twinOverTick60, 0, 31);
                        for (int i = 0; i < game.Players.Length; i++)
                        {
                            var pl = game.Players[i];
                            if (pl.HitTicks > 0 || i == 0)
                                art.Sprite(23 + i, pl.HitX > 0f ? pl.HitX : pl.X, pl.HitY > 0f ? pl.HitY : pl.Y, electroFrame, 1);
                        }
                        DrawTwinInScreenHud(showStocks: true);
                    }
                    else if (twinOverTick60 < 64f)
                    {
                        DrawTwinPlayfieldMapAndEntities(hideHostiles: true);
                        int wipeTiles = Mathf.Clamp((int)((twinOverTick60 - 32f) * 0.5f) + 1, 1, 16);
                        DrawTwinSpiralWipeCrt(wipeTiles);
                        // SCORE and score digits remain on render priority 3 above the priority 11 black spiral wipe tiles!
                        DrawTwinInScreenHud(showStocks: false);
                    }
                    else
                    {
                        Box(new Rect(0, 0, 240, 240), Color.black);
                        art.Sprite(12, 120f, 120f); // Layout 12 Pic_GameOver (133/037, 256x16 centered at (120, 120), FUN_0053e9c0)
                    }
                }
                finally { GUI.EndGroup(); }

                DrawTwinCabinetFrame();
                if (twinOverTick60 >= 72f && GUI.Button(new Rect(-120, 0, 240, 240), GUIContent.none, GUIStyle.none) && !IsPointerOverUgui(-1))
                {
                    ranking = true;
                    twinOverTick60 = Mathf.Max(twinOverTick60, 188f);
                }
                return;
            }

            // Active round / inter-stage transitions inside 240x240 CRT
            Box(new Rect(-120, 0, 240, 240), Color.black);
            GUI.BeginGroup(new Rect(-120, 0, 240, 240));
            try
            {
                if (game.State == Phase.Clear && game.Time > 32)
                {
                    if (game.Stage.Number < 5)
                        DrawTwinInterStageCrt(game.Stage.Number + 1);
                    else
                        Box(new Rect(0, 0, 240, 240), Color.black);
                }
                else
                {
                    bool clearingWipe = game.State == Phase.Clear;
                    DrawTwinPlayfieldMapAndEntities(hideHostiles: clearingWipe);
                    if (!clearingWipe)
                    {
                        for (int i = 0; i < game.Players.Length; i++) DrawBombSight(game.Players[i]);
                    }
                    for (int i = 0; i < game.Players.Length; i++) Plane(game.Players[i], i);

                    // Stage 2..5 start un-wipes the 16 black spiral tiles in reverse (16 -> 0 over 32 frames, FUN_00537e18:106-113)
                    if (game.State == Phase.Ready && (game.Stage.Number > 1 || game.LoopCount > 0))
                    {
                        int remainTiles = Mathf.Clamp((32 - game.Time) / 2, 0, 16);
                        if (remainTiles > 0) DrawTwinSpiralWipeCrt(remainTiles);
                    }
                    else if (clearingWipe)
                    {
                        int wipeTiles = Mathf.Clamp(game.Time / 2, 0, 16);
                        if (wipeTiles > 0) DrawTwinSpiralWipeCrt(wipeTiles);
                    }

                    DrawTwinInScreenHud(showStocks: !clearingWipe);
                }

                if (Vertical) companion?.DrawMiracleOverlay(new Rect(0, 0, 240, 240), font);

                if (paused)
                {
                    Box(new Rect(0, 0, 240, 240), new Color(0f, 0f, 0f, .35f));
                    if ((((int)(Time.unscaledTime * 2f)) & 1) == 0)
                        ArcadeTextCrt(100f, 120f, "PAUSE");
                }
            }
            finally { GUI.EndGroup(); }

            // Draw Package_00126/Cabinet.l2rg ON TOP of the 240x240 CRT so Pic_gradation01 frames the CRT inner edges!
            DrawTwinCabinetFrame();

            if (paused && GUI.Button(new Rect(-120, 0, 240, 240), GUIContent.none, GUIStyle.none) && !IsPointerOverUgui(-1))
                Pause(false);
        }

        void DateIntro()
        {
            Text(0,80,"与"+NameOfPartner+"合作",16,Mint);
            if(art==null)
            {
                Text(0,188,"兵 蜂 ＋",22,Gold);
                Text(0,242,error??"旧版 LPK 缺少兵蜂关卡数据，可导入 TwinBee.zip 或使用新版构建器重打 LPK",10,Color.white,294);
                if(picking){Text(0,396,"正在读取…",12,Mint);return;}
                if(Button(0,394,166,"选择补充包",true)) Select();
            }
            else
            {
                if(page==0)
                {
                    GUI.DrawTextureWithTexCoords(new Rect(-120,125,240,180),art.Get(134,0),
                        new Rect(96f/512f,8f/256f,320f/512f,240f/256f));
                    Text(0,334,"按 A 或点击开始",12,Gold);
                }
                else
                {
                    Box(new Rect(-120,125,240,160),Color.black);
                    GUI.DrawTexture(new Rect(-118,140,236,118),art.Get(136,0),ScaleMode.ScaleToFit);
                    Text(0,322,"准备好了吗？",14,Color.white);
                }
                if(Button(0,394,166,page==0?"下一步":"开始游戏",true)){Next();return;}
            }
            if(testing) Text(0,365,testWarning??TestLooks[testLook],10,Gold);
            if(Button(0,440,166,testing?"返回选关":"返回"))
            {
                if(testing) ResetTest(); else Exit();
            }
        }

        // Shared Package_00094/AttentionStart.l2rg 400x240 landscape orientation notice screen (matching PazzleDama)
        void DrawAttentionStartPage()
        {
            if (art == null || !art.HasAttentionStart) { Next(); return; }
            GUI.BeginGroup(new Rect(-200f, 0f, 400f, 240f));
            try
            {
                if (Event.current.type == EventType.Repaint)
                {
                    float scrollV = (Time.unscaledTime * 16f % 64f) / 64f;
                    GUI.DrawTextureWithTexCoords(new Rect(0f, 0f, 400f, 240f), art.AttentionTextures[0],
                        new Rect(0f, scrollV, 400f / 64f, 240f / 64f));

                    float angle = (Time.unscaledTime * 72f) % 360f;
                    Experiments.PrismLayout.DrawRotatedQuad(GUI.matrix, art.AttentionTextures[4],
                        new Vector2(200f, 120f), 256f, 256f, angle, new Rect(0f, 0f, 1f, 1f), Color.white);

                    static void SubSprite(Texture2D tex, Rect dst, float sx, float sy, float sw, float sh)
                    {
                        if (!tex) return;
                        GUI.DrawTextureWithTexCoords(dst, tex, new Rect(
                            (sx + .5f) / tex.width,
                            (tex.height - sy - sh + .5f) / tex.height,
                            (sw - 1f) / tex.width,
                            (sh - 1f) / tex.height));
                    }
                    SubSprite(art.AttentionTextures[3], new Rect(168f, 77f, 64f, 96f), 32f, 16f, 64f, 96f);
                    SubSprite(art.AttentionTextures[6], new Rect(70f, 13f, 262f, 24f), 128f, 5f, 262f, 24f);
                    SubSprite(art.AttentionTextures[5], new Rect(82f, 196f, 241f, 45f), 10f, 2f, 241f, 45f);
                }
            }
            finally { GUI.EndGroup(); }

            if (GUI.Button(new Rect(-200f, 0f, 400f, 240f), GUIContent.none, GUIStyle.none) && !IsPointerOverUgui(-1))
                Next();
        }

        // Authentic TwinBee+ Title screen inside 240x240 CRT (FUN_005376d0)
        void DrawTwinTitle()
        {
            Box(new Rect(-120,0,240,240),Color.black);
            GUI.BeginGroup(new Rect(-120,0,240,240));
            try
            {
                art.Sprite(0,120f,72f,0,0,136); // Pic_Title (256x128 centered at (120, 72))
                if((((int)twinVisual30/15)&1)==0)
                    ArcadeTextCrt(80f,170f,"PRESS START");
                ArcadeTextCrt(65f,190f,"1 OR 2 PLAYERS");
                ArcadeTextCrt(160f,220f,"CREDIT02");
            }
            finally { GUI.EndGroup(); }

            DrawTwinCabinetFrame();
            if(GUI.Button(new Rect(-120,0,240,240),GUIContent.none,GUIStyle.none) && !IsPointerOverUgui(-1))
                Next();
        }

        void OnGUI()
        {
            if(closed || !changed) return;
            var previousMatrix=GUI.matrix; var oldColor=GUI.color; var oldDepth=GUI.depth;
            try
            {
                GUI.depth=-10000; GUI.color=Color.white;
                GUI.matrix=Matrix4x4.identity;
                if(overlayCanvas==null) Box(new Rect(0,0,Screen.width,Screen.height),Color.black);
                bool showTestSetup = !InRound && testing && !previewIntro;
                float activeViewPxW = 0f, activeViewPxH = 0f, activeViewTopPx = 0f;
                if(PortraitLayout || showTestSetup)
                {
                    Frame(out float scale,out var origin);
                    GUI.matrix=Matrix4x4.TRS(origin,Quaternion.identity,new Vector3(scale,scale,1));
                    Box(PortraitLayout?new Rect(-150,0,300,578):new Rect(-212,0,424,240),Navy);
                }
                else if(IsPortraitWindow)
                {
                    float viewW = LandscapeViewWidth240;
                    float uiScale = LandscapeUiScale(Screen.width, Screen.height);
                    float viewScale = Mathf.Min(uiScale, Screen.width / viewW);
                    ArcadeCompanion.ComputePortraitFallbackLayout(
                        Screen.width, Screen.height, Screen.safeArea, 1f,
                        out _, out float gameCenterY, out _, out _);
                    activeViewPxW = viewW * viewScale;
                    activeViewPxH = 240f * viewScale;
                    activeViewTopPx = Screen.height * .5f + gameCenterY * uiScale - activeViewPxH * .5f;
                    var origin = new Vector2(Screen.width * .5f, activeViewTopPx);
                    GUI.matrix = Matrix4x4.TRS(origin, Quaternion.identity, new Vector3(viewScale, viewScale, 1));
                }
                else
                {
                    float viewW = LandscapeViewWidth240;
                    float viewScale = Mathf.Min(Screen.height / 240f, Screen.width / viewW);
                    activeViewPxW = viewW * viewScale;
                    activeViewPxH = 240f * viewScale;
                    activeViewTopPx = (Screen.height - activeViewPxH) * .5f;
                    var origin = new Vector2(Screen.width * .5f, activeViewTopPx);
                    GUI.matrix = Matrix4x4.TRS(origin, Quaternion.identity, new Vector3(viewScale, viewScale, 1));
                }

                if(kung)
                {
                    DrawKung();
                }
                else if(PortraitIntro)
                {
                    DateIntro();
                }
                else if(art==null)
                {
                    Text(0,51,"兵 蜂 ＋",22,Gold);
                    Text(0,91,error??"旧版 LPK 缺少兵蜂关卡数据，请选择 TwinBee.zip 或使用新版 LPK",10,Color.white,380);
                    if(!picking && Button(0,134,142,"选择补充包",true)) Select();
                    if(!picking && Button(0,170,142,"返回")) Exit();
                    if(picking) Text(0,138,"正在读取…",12,Mint);
                }
                else if(game==null && testing) TestSetup();
                else if(game==null)
                {
                    if(page==0)
                    {
                        GUI.DrawTextureWithTexCoords(new Rect(-160,0,320,240),art.Get(134,0),
                            new Rect(96f/512f,8f/256f,320f/512f,240f/256f));
                        if(GUI.Button(new Rect(-160,0,320,240),GUIContent.none,GUIStyle.none) && !IsPointerOverUgui(-1))
                            Next();
                    }
                    else if(page < TitlePageIndex)
                    {
                        DrawAttentionStartPage();
                    }
                    else
                    {
                        DrawTwinTitle();
                    }
                }
                else Playfield();

                if(activeViewPxW > 0f && Event.current.type == EventType.Repaint)
                {
                    var prevMat = GUI.matrix;
                    GUI.matrix = Matrix4x4.identity;
                    float leftW = Mathf.Floor((Screen.width - activeViewPxW) * .5f);
                    if(leftW > .5f)
                    {
                        Box(new Rect(0, 0, leftW, Screen.height), Color.black);
                        Box(new Rect(Screen.width - leftW, 0, leftW + 2f, Screen.height), Color.black);
                    }
                    float topH = Mathf.Floor(activeViewTopPx);
                    if(topH > .5f)
                        Box(new Rect(0, 0, Screen.width, topH), Color.black);
                    float bottomY = Mathf.Ceil(activeViewTopPx + activeViewPxH);
                    if(Screen.height - bottomY > .5f)
                        Box(new Rect(0, bottomY, Screen.width, Screen.height - bottomY + 2f), Color.black);
                    GUI.matrix = prevMat;
                }

                if(ShowOverlayButtons)
                    DrawVirtualController(!InRound || Over || paused);

                if(ShowPartnerPip && companion!=null)
                {
                    float uiScale = LandscapeUiScale(Screen.width, Screen.height);
                    GUI.matrix = Matrix4x4.TRS(new Vector3(Screen.width * .5f, Screen.height * .5f, 0), Quaternion.identity, new Vector3(uiScale, uiScale, 1));
                    string statusTag = kung
                        ? (duel != null && duel.Assisted ? NameOfPartner + "操作中" : NameOfPartner)
                        : (game != null && game.Formation != JoinFormation.None
                            ? (game.Formation == JoinFormation.SideBySide ? "火鸟合体" : "星弹合体")
                            : NameOfPartner);
                    bool twinLoanActive = !kung && game != null && game.LoanTime > 0 && !paused && !Over;
                    bool kungTakeBackActive = HasKungPartnerTakeBackOverlay;
                    bool arcadeUnplugged = InRound && Vertical && companion.State?.Unplugged == true;
                    bool pipInteractive = !paused && !Over && !twinLoanActive && !arcadeUnplugged;
                    var pipRect240 = GetPartnerPipRect240();
                    float maxBottom240 = GetPartnerCompanionMaxBottom240();
                    companion.DrawStreamerPip(pipRect240, font, pipInteractive, statusTag,
                        kung && duel != null ? () => duel.BoostHandoffFromTouch() : (System.Action)null,
                        showLoanChoices: twinLoanActive,
                        loanTicks: twinLoanActive ? game.LoanTime : 0,
                        selectedLoanChoice: twinLoanCursor,
                        onLoanReply: GivePlane,
                        maxBottomY: maxBottom240,
                        compactSubtitleForOverlay: kungTakeBackActive);
                    if (kungTakeBackActive)
                        DrawKungPartnerTakeBackButton240(pipRect240, maxBottom240);

                    if (testing && InRound && !paused && !Over && companion.Ready && !companion.Chat.Asking)
                    {
                        float halfW = (Screen.width * .5f) / uiScale;
                        Rect sa = (Screen.safeArea.width >= 1f && Screen.safeArea.height >= 1f) ? Screen.safeArea : new Rect(0, 0, Screen.width, Screen.height);
                        float safeLeft = Mathf.Max(-halfW, (sa.xMin - Screen.width * .5f) / uiScale);
                        if (Button(safeLeft + 24f, -40f, 44f, "问答")) companion.TryAskQuestion(true);
                        if (Button(safeLeft + 24f, -16f, 44f, "奇迹"))
                        {
                            if (kung) OnKungMiracleCandidate(1);
                            else OnTwinMiracleCandidate(1);
                        }
                    }
                }

                if(transitionFade>.01f)
                {
                    GUI.matrix=Matrix4x4.identity;
                    Box(new Rect(0,0,Screen.width,Screen.height),new Color(0,0,0,transitionFade));
                }
            }
            finally { GUI.matrix=previousMatrix; GUI.color=oldColor; GUI.depth=oldDepth; }
        }
    }
}
