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
                    GUI.color = down ? new Color(1.38f, 1.38f, 1.38f, 1f) : Color.white;
                    GUI.DrawTexture(drawRect, tex, ScaleMode.StretchToFill, true);
                    GUI.color = old;
                }
                else
                {
                    Box(drawRect, down ? new Color(.50f, .50f, .50f, 1f) : new Color(.35f, .35f, .35f, 1f), art?.Disc);
                }
                int fontSize = Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(hit.width, hit.height) * .52f), 11, 22);
                Text(drawRect.center.x, drawRect.center.y, symbol, fontSize, Color.white, drawRect.width);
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
            GetPadRects(out var rLeft, out var rRight, out var rUp, out var rDown, out var rA, out var rB, out _);
            bool activePlay = !menuMode && InRound && !paused && !Over;
            bool hitLeft = FramePadButton(rLeft, "←", activePlay && pad.X < -.35f);
            bool hitRight = FramePadButton(rRight, "→", activePlay && pad.X > .35f);
            bool hitUp = FramePadButton(rUp, "↑", activePlay && pad.Y < -.35f);
            bool hitDown = FramePadButton(rDown, "↓", activePlay && pad.Y > .35f);
            bool hitA = FramePadButton(rA, "A", activePlay && pad.Bomb);
            bool hitB = FramePadButton(rB, "B", activePlay && pad.Shoot);
            GUI.matrix = saved;

            if (activePlay) return;
            if (Over && ranking && rank > 0)
            {
                if (hitLeft) initialCursorSlot = (initialCursorSlot + 2) % 3;
                if (hitRight) initialCursorSlot = (initialCursorSlot + 1) % 3;
                if (hitUp) CycleInitial(initialCursorSlot, -1);
                if (hitDown) CycleInitial(initialCursorSlot, 1);
                if (hitB) { ranking = false; return; }
                return;
            }
            if (!InRound)
            {
                if (hitA && error == null && art != null) Next();
                else if (hitB)
                {
                    if (page > 0) page = 0;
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
                if (hitA)
                {
                    if (ranking) ranking = false;
                    else StartRound();
                }
                else if (hitB)
                {
                    if (ranking) ranking = false;
                    else HandleOverlayExitClick();
                }
            }
        }

        void DrawTwinScoreDigits(int score, float rightX, float topY, float cellSize = 12f)
        {
            var sheet = art?.Get(133, 30);
            string s = Mathf.Max(0, score).ToString();
            if (!sheet)
            {
                Text(rightX - s.Length * 4f, topY + 6f, s, 10, Color.white, 120f);
                return;
            }
            float step = cellSize * .85f;
            for (int i = 0; i < s.Length; i++)
            {
                int digit = s[s.Length - 1 - i] - '0';
                if (digit < 0 || digit > 9) continue;
                int col = digit % 4, row = digit / 4;
                float u = col * .25f;
                float v = 1f - (row + 1) * .25f;
                float x = rightX - (i + 1) * step;
                GUI.DrawTextureWithTexCoords(new Rect(x, topY, cellSize, cellSize), sheet, new Rect(u, v, .25f, .25f));
            }
        }

        void DrawTwinInScreenHud()
        {
            if (Event.current.type != EventType.Repaint) return;
            var scoreLbl = art?.Get(133, 62);
            if (scoreLbl) GUI.DrawTexture(new Rect(6, 6, 96, 12), scoreLbl, ScaleMode.ScaleToFit);
            else Text(34, 12, "SCORE", 10, Color.white, 64);
            DrawTwinScoreDigits(game.TeamScore, 232f, 6f, 12f);

            var stockTex = art?.Get(133, 65);
            int p0Lives = Mathf.Clamp(game.Players[0].Stock, 0, 5);
            for (int k = 0; k < p0Lives; k++)
            {
                if (stockTex) GUI.DrawTexture(new Rect(8 + k * 14, 222, 13, 13), stockTex, ScaleMode.ScaleToFit);
                else Box(new Rect(8 + k * 12, 224, 9, 9), Blue);
            }
            if (game.Pair && game.Players.Length > 1)
            {
                int p1Lives = Mathf.Clamp(game.Players[1].Stock, 0, 5);
                for (int k = 0; k < p1Lives; k++)
                {
                    if (stockTex)
                    {
                        var old = GUI.color;
                        GUI.color = new Color(1f, .72f, .82f, 1f);
                        GUI.DrawTexture(new Rect(219 - k * 14, 222, 13, 13), stockTex, ScaleMode.ScaleToFit);
                        GUI.color = old;
                    }
                    else Box(new Rect(222 - k * 12, 224, 9, 9), Red);
                }
            }
        }

        void DrawBombSight(Pilot p)
        {
            if (!p.Active || p.Arms <= 0) return;
            float sx = p.X, sy = p.Y - 46f;
            if (sy < 18f) return;
            bool lockOn = false;
            foreach (var it in game.Items)
            {
                if (it.Delay > 0 || it.Age == 0 || it.Dead || it.K != Kind.Ground) continue;
                if (Mathf.Abs(it.X - sx) < 16f && Mathf.Abs(it.Y - sy) < 16f) { lockOn = true; break; }
            }
            if (lockOn && (game.Tick & 2) != 0) GUI.color = new Color(1f, .55f, .35f, 1f);
            art.Sprite(27, sx, sy, game.Tick);
            GUI.color = Color.white;
        }

        void Plane(Pilot p,int index)
        {
            if(!p.Active) return;
            if(p.Clone)
            {
                for(int i=2;i>=1;i--)
                {
                    int k=(game.Tick+32-10*i)%32;
                    GUI.color=new Color(1,1,1,.55f);
                    art.Sprite(23+index,p.TrailX[k],p.TrailY[k],game.Tick);
                }
                GUI.color=Color.white;
            }
            if(p.Invincible>0 && game.Tick%6<3) return;
            if(p.Shield>0) art.Sprite(index==0?19:21,p.X,p.Y,game.Tick);
            if(p.Arms>0) art.Sprite(1,p.X,p.Y+5,game.Tick);
            if(p.Arms>1) art.Sprite(2,p.X,p.Y+5,game.Tick);
            art.Sprite(23+index,p.X,p.Y,game.Tick);
        }

        void DrawItem(Item it)
        {
            float x=it.X,y=it.Y;
            int t=it.Age, level=game.Stage.Number;
            if(it.Flash>0) GUI.color=new Color(1,.5f,.5f,1);
            switch(it.K)
            {
                case Kind.Boss: art.Sprite(0,x,y,t,0,126+level); break;
                case Kind.Enemy: art.Sprite(EnemyLayout[level-1][it.Type],x,y,t,it.Hits,126+level); break;
                case Kind.Satellite:
                    int clip=level==5?(it.Index==1?2:y<110?1:0):level==4 && t>150?1:0;
                    art.Sprite(1,x,y,t,clip,126+level);
                    break;
                case Kind.Ground: art.Sprite(15-it.Type,x,y,t,1); break;
                case Kind.Cloud: art.Sprite(7,x,y,t); break;
                case Kind.Bell: art.Sprite(3,x,y,t,it.Type); break;
                case Kind.Bomb: art.Sprite(10,x,y,t); break;
                case Kind.Prize: art.Sprite(16,x,y,t,it.Type); break;
                case Kind.Bullet:
                    if(it.Type!=0) art.Sprite(1,x,y,t,0,126+level,.58f);
                    else art.Sprite(11,x,y,t);
                    break;
                case Kind.Shot: art.Sprite(it.Type==2?29:26,x,y,t); break;
                case Kind.Rescue: art.Sprite(0,x,y,t); break;
                case Kind.Burst: art.Sprite(9,x,y,t,Mathf.Min(2,t/5),133,.62f); break;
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

        void DrawUnpluggedOverlay()
        {
            Box(new Rect(-120,0,240,240),Color.black);
            Text(0,82,"NO  SIGNAL",18,Red);
            Text(0,112,NameOfPartner+"赌气关掉了街机电源…",11,Color.white);
            if(Button(-48,158,88,"重新开机",true)) StartRound();
            if(Button(48,158,88,"离开机台")) Exit();
        }

        static readonly string[] OrdinalRanks={"1ST","2ND","3RD","4TH","5TH","6TH","7TH","8TH","9TH","10TH"};

        void DrawRankingOverlay()
        {
            Box(new Rect(-120,0,240,240),Color.black);
            Text(0,18,testing?"试算排名 · 不保存":"SCORE  RANKING",12,Color.white);
            Text(-68,34,"RANK",9,Color.white,60);
            Text(8,34,"SCORE",9,Color.white,80);
            for(int i=0;i<RankedPlaces;i++)
            {
                int y=50+i*14;
                bool mine=i+1==rank;
                var ink=mine?new Color(.92f,.32f,.92f,1f):Color.white;
                Text(-72,y,OrdinalRanks[i],9,ink,44);
                Text(8,y,scores[i].ToString(),9,ink,88);
                Text(76,y,rankNames[i]??"AAA",9,ink,44);
            }
            if(rank>0)
            {
                Text(-76,192,"NAME",8,Mint,44);
                for(int c=0;c<3;c++)
                {
                    float cx=-24+c*34;
                    if(Button(cx,178,24,"▲")) { initialCursorSlot=c; CycleInitial(c,-1); }
                    if(Button(cx,196,24,entryInitials[c].ToString(),true)) { initialCursorSlot=c; CycleInitial(c,1); }
                    if(Button(cx,214,24,"▼")) { initialCursorSlot=c; CycleInitial(c,1); }
                }
                if(Button(82,214,48,"返回")) ranking=false;
            }
            else
            {
                if(Button(0,214,76,"返回")) ranking=false;
            }
        }

        void Playfield()
        {
            int lampClip=companion?.State!=null && (companion.State.Chanting || companion.State.BannerTicks>0) ? 2 :
                (game.Players[0].Invincible>120 || game.Enraged ? 3 : game.Pair ? 1 : 0);
            art.Sprite(0,0,120,game.Tick,lampClip,126);
            GUI.BeginGroup(new Rect(-120,0,240,240));
            try
            {
                art.Map(game.Stage,game.Tick);
                for(int layer=0;layer<2;layer++)
                foreach(var it in game.Items)
                {
                    if(it.Delay>0 || it.Age==0 || it.Dead) continue;
                    bool low=it.K==Kind.Ground || it.K==Kind.Cloud || it.K==Kind.Prize;
                    if(low==(layer==0)) DrawItem(it);
                }
                for(int i=0;i<game.Players.Length;i++) DrawBombSight(game.Players[i]);
                for(int i=0;i<game.Players.Length;i++) Plane(game.Players[i],i);
                DrawTwinInScreenHud();
            }
            finally { GUI.EndGroup(); }

            if(Vertical) companion?.DrawMiracleOverlay(new Rect(-120,0,240,240),font);
            if(Vertical && companion?.State?.Unplugged==true)
            {
                DrawUnpluggedOverlay();
                return;
            }

            if(!paused && !Over && game.LoanTime==0)
            {
                if(game.Players[0].Stock<0 && game.Pair && game.Players[1].Stock>0)
                {
                    Box(new Rect(-88,92,176,48),new Color(.03f,.07f,.15f,.92f));
                    Text(0,106,NameOfPartner+"准备借给你一架…",9,Mint);
                    if(Button(0,126,90,"马上借一架",true)) game.Borrow(0);
                }
                if(game.State==Phase.Flying) return;
            }
            if(Over && ranking)
            {
                DrawRankingOverlay();
                return;
            }
            if(Over)
            {
                Box(new Rect(-120,0,240,240),Color.black);
                bool won=game.State==Phase.Won;
                var goSprite=!won?art?.Get(133,37):null;
                if(goSprite) GUI.DrawTexture(new Rect(-86,38,172,18),goSprite,ScaleMode.ScaleToFit);
                else Text(0,48,won?"ALL CLEAR":"GAME OVER",18,Gold);
                string loopTag=game.LoopCount>0?$"  LOOP {game.LoopCount+1}":"";
                Text(0,70,"STAGE  "+game.Stage.Number+"   "+(game.Pair?"合作":"单人")+loopTag,10,Mint);
                if(game.Pair)
                {
                    Text(-52,88,"1P  "+game.Players[0].Score,9,Blue);
                    Text(52,88,NameOfPartner+"  "+game.Players[1].Score,9,Red);
                }
                Text(0,game.Pair?106:96,"SCORE   "+game.TeamScore,13,Color.white);
                string title=testing?"试算排名（不保存）":"SCORE RANKING";
                if(rank>0) title+="  #"+rank;
                if(Button(0,128,184,title)){ranking=true;return;}
                if(won && Button(0,154,184,$"二周目挑战 (LOOP {game.LoopCount+2})",true)){ContinueNextLoop();return;}
                if(!won && testing && Button(0,156,184,"重新选关")){ResetTest();return;}
                int row=(won || testing)?184:166;
                if(Button(-48,row,88,"再来一次",!won)){StartRound();return;}
                if(Button(48,row,88,testing?"退出测试":partner>=0?"返回同行":"退出")) Exit();
                return;
            }
            bool transition=!paused && game.LoanTime==0;
            Box(new Rect(-105,transition?96:50,210,transition?48:142),new Color(.025f,.065f,.14f,.94f));
            if(paused)
            {
                Text(0,72,"暂 停",16,Gold);
                if(Button(0,104,136,"继续",true)) Pause(false);
                if(testing)
                {
                    if(Button(-49,144,90,"重新选关")) ResetTest();
                    else if(Button(49,144,90,"退出测试")) Exit();
                }
                else if(Button(0,144,136,"退出游戏")) Exit();
            }
            else if(game.LoanTime>0)
            {
                Text(0,92,"借给"+NameOfPartner+"一架备机？",13,Color.white);
                Box(new Rect(-88,114,176*game.LoanTime/150f,2),Mint);
                string yesText=companion?.LoanOptions?.Length>=2 && !string.IsNullOrEmpty(companion.LoanOptions[0]) ? companion.LoanOptions[0] : "借给她";
                string noText=companion?.LoanOptions?.Length>=2 && !string.IsNullOrEmpty(companion.LoanOptions[1]) ? companion.LoanOptions[1] : "不借";
                if(Button(-46,145,84,yesText,true)) GivePlane(true);
                if(Button(46,145,84,noText)) GivePlane(false);
            }
            else Text(0,120,game.State==Phase.Clear?"STAGE  CLEAR":"STAGE  "+game.Stage.Number,18,Color.white);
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

        void DrawTwinTitle()
        {
            art.Sprite(0,0,120,0,0,126);
            Box(new Rect(-120,0,240,240),Color.black);
            GUI.DrawTexture(new Rect(-118,36,236,118),art.Get(136,0),ScaleMode.ScaleToFit);
            if(((int)(Time.realtimeSinceStartup*2.2f)&1)==0)
                Text(0,168,"PRESS  START",11,Color.white);
            Text(0,188,partner<0?"1 OR 2 PLAYERS":"2P CO-OP  ("+NameOfPartner+")",10,Color.white);
            Text(70,222,"CREDIT 02",9,Color.white,96);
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
                Box(new Rect(0,0,Screen.width,Screen.height),Color.black);
                bool showTestSetup = !InRound && testing && !previewIntro;
                if(PortraitLayout || showTestSetup)
                {
                    Frame(out float scale,out var origin);
                    GUI.matrix=Matrix4x4.TRS(origin,Quaternion.identity,new Vector3(scale,scale,1));
                    Box(PortraitLayout?new Rect(-150,0,300,578):new Rect(-212,0,424,240),Navy);
                }
                else
                {
                    float viewW = LandscapeViewWidth240;
                    float viewScale = Mathf.Min(Screen.height / 240f, Screen.width / viewW);
                    var origin = new Vector2(Screen.width * .5f, (Screen.height - 240f * viewScale) * .5f);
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
                    else
                    {
                        DrawTwinTitle();
                    }
                }
                else Playfield();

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
                    bool pipInteractive = !paused && !Over && (game == null || game.LoanTime == 0);
                    companion.DrawStreamerPip(GetPartnerPipRect240(), font, pipInteractive, statusTag,
                        kung && duel != null ? () => duel.BoostHandoffFromTouch() : (System.Action)null);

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
