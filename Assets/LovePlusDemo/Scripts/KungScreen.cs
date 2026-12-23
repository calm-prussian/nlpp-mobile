using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Demo.Bee
{
    public sealed partial class TwinHost
    {
        bool kung, takeBack, keepFighting;
        int bestKungScore=10000;
        KungMatch duel;
        TwinFlight.Pad buffered;
        readonly Dictionary<int,Texture2D> kungImages=new Dictionary<int,Texture2D>();
        readonly Texture2D[] kungCabinetTextures=new Texture2D[11];
        readonly Texture2D[] kungHudExtras=new Texture2D[9]; // 0=139/005 Name, 1=139/050 Stock, 2=139/051 GageFrame, 3=139/053 Miracle, 4=139/052 HpGauge, 5=139/000 Arrow, 6=139/082 Question, 7=139/084 Obj, 8=154/000 Copyright
        TwinLayout kungCabinetLayout;
        static readonly string[] KungEnemyNames={"BUCHU","STAR","NUNCHA","POLE","FEEDLE","CHAIN","CLUB","FAN","SWORD","TONFUN","BLUES","SYAORIN"};
        static readonly int[] StageSizes={9,17,16,12,9,9,8,14,15,8,11,11};
        static readonly Rect TakeBackArea=new Rect(-62,139,124,28);
        bool CanTakeBack=>duel!=null && duel.State==KungMatch.Phase.Change && duel.Assisted;
        float kungQnaAccumulator;

        void LoadKung()
        {
            art=new TwinArt();
            art.LoadDisc();
            try
            {
                using(var reader=new Experiments.PrismMobileArt(null,false))
                {
                    void LoadImage(int group,int id)
                    {
                        var texture=reader.LoadTexture(group,id);
                        if(!texture) throw new InvalidDataException($"Missing image {group}/{id}");
                        texture.filterMode=FilterMode.Point;
                        kungImages.Add(group*1000+id,texture);
                    }
                    LoadImage(140,0);
                    LoadImage(154,1);
                    for(int i=1;i<=41;i++) if(i!=5) LoadImage(139,i);
                    LoadImage(139,83);
                    LoadImage(139,85);
                    for(int i=54;i<=81;i++) LoadImage(139,i);
                    for(int j=0;j<StageSizes.Length;j++)
                        for(int i=0;i<StageSizes[j];i++) LoadImage(141+j,i);

                    // Optional Package_00137 Cabinet.l2rg bezel & Package_00139 HUD plates (kept separate from kungImages count=211)
                    try
                    {
                        var cabBytes=reader.LoadLayout(137,"Cabinet");
                        if(cabBytes!=null)
                        {
                            for(int i=0;i<11;i++)
                            {
                                kungCabinetTextures[i]=reader.LoadTexture(137,i);
                                if(kungCabinetTextures[i]) kungCabinetTextures[i].filterMode=FilterMode.Point;
                            }
                            kungCabinetLayout=TwinLayout.Parse(cabBytes,0);
                        }
                    }
                    catch { kungCabinetLayout=null; }

                    try
                    {
                        int[] extraGroups={139,139,139,139,139,139,139,139,154};
                        int[] extraIds={5,50,51,53,52,0,82,84,0};
                        for(int i=0;i<extraIds.Length;i++)
                        {
                            try
                            {
                                kungHudExtras[i]=reader.LoadTexture(extraGroups[i],extraIds[i]);
                                if(kungHudExtras[i]) kungHudExtras[i].filterMode=FilterMode.Point;
                            }
                            catch { kungHudExtras[i]=null; }
                        }
                    }
                    catch { }
                }
            }
            catch(Exception ex)
            {
                ReleaseKung();
                error="当前资源缺少功夫图像，请检查导入的 LPK。";
                Debug.LogWarning("Kung Fu: "+ex.Message);
            }
        }

        void ReleaseKung()
        {
            foreach(var image in kungImages.Values)
            {
                if(!image) continue;
                if(Application.isPlaying) Destroy(image);
                else DestroyImmediate(image);
            }
            kungImages.Clear();
            for(int i=0;i<kungCabinetTextures.Length;i++)
            {
                if(!kungCabinetTextures[i]) continue;
                if(Application.isPlaying) Destroy(kungCabinetTextures[i]);
                else DestroyImmediate(kungCabinetTextures[i]);
                kungCabinetTextures[i]=null;
            }
            for(int i=0;i<kungHudExtras.Length;i++)
            {
                if(!kungHudExtras[i]) continue;
                if(Application.isPlaying) Destroy(kungHudExtras[i]);
                else DestroyImmediate(kungHudExtras[i]);
                kungHudExtras[i]=null;
            }
            kungCabinetLayout=null;
        }

        void UpdateKung()
        {
            if(pad.Shoot || pad.Bomb) buffered=pad;
            // Companion Q&A and Miracle timers run at 60 Hz even while Kung-Fu combat steps at 15 Hz.
            kungQnaAccumulator+=Mathf.Min(.15f,Time.unscaledDeltaTime);
            while(kungQnaAccumulator>=1f/60f)
            {
                kungQnaAccumulator-=1f/60f;
                if(Vertical && companion?.State!=null && duel!=null && !duel.Over)
                {
                    if(companion.State.StepTimers(1,out int mSlot,out bool mPrank,out int mSpeech))
                    {
                        companion.Speak(mSpeech,force:true);
                        ResolveKungMiracle(mSlot,mPrank);
                    }
                    duel.ScoreShift=companion.State.EnrageTicks>0?2:1;
                    if(!companion.State.Chanting && !companion.State.Unplugged)
                    {
                        if(duel.HasHandedOff)
                            companion.Chat.RepeatInterval=duel.Assisted?100:80;
                        companion.StepQuestion60Hz(duel.State==KungMatch.Phase.Fight);
                    }
                }
            }

            if(Vertical && companion?.State!=null && (companion.State.Chanting || companion.State.Unplugged))
            {
                accumulator=0;
                return;
            }

            const float step=1f/15;
            while(accumulator>=step && !duel.Over)
            {
                bool declineHandoff = keepFighting || (duel.State == KungMatch.Phase.Change && !CanTakeBack && (buffered.Shoot || pad.Shoot));
                duel.Step(buffered.Shoot || buffered.Bomb?buffered:pad,takeBack,declineHandoff);
                takeBack=false;
                keepFighting=false;
                buffered=default;
                accumulator-=step;
                if(duel.Over) { Record(); break; }
            }
        }

        void KungIntro()
        {
            if(testing && !previewIntro) { TestSetup(); return; }
            bool tall=PortraitIntro;
            int offset=tall?125:0;
            if(tall) Text(0,74,"和"+NameOfPartner+"轮流玩",16,Mint);
            if(page==0)
            {
                var cardRect=tall?new Rect(-120,offset+4,240,180):new Rect(-160,0,320,240);
                GUI.DrawTextureWithTexCoords(cardRect,kungImages[140000],
                    new Rect(96f/512,8f/256,320f/512,240f/256));
                if(tall) Text(0,offset+196,"按 A 或点击开始",11,Gold);
                else if(GUI.Button(cardRect,GUIContent.none,GUIStyle.none) && !IsPointerOverUgui(-1)) { Next(); return; }
            }
            else
            {
                if(!tall && kungCabinetLayout!=null)
                    kungCabinetLayout.Draw(0,0,0,120,1f,idx=>idx>=0 && idx<11?kungCabinetTextures[idx]:null);
                var crtRect=tall?new Rect(-120,offset+16,240,164):new Rect(-120,0,240,240);
                Box(crtRect,Color.black);
                float baseY=tall?offset+16:0;
                GUI.DrawTexture(new Rect(-115,baseY+(tall?36:66),230,29),kungImages[154001]);
                if(((int)(Time.realtimeSinceStartup*2.2f)&1)==0)
                    ArcadeText(-72,(int)(baseY+(tall?86:132)),"PRESS START BUTTON");
                if(kungHudExtras[8])
                    GUI.DrawTexture(new Rect(-112,baseY+(tall?120:186),224,14),kungHudExtras[8],ScaleMode.ScaleToFit);
                ArcadeText(44,(int)(baseY+(tall?142:208)),"CREDIT01");
                if(!tall && GUI.Button(crtRect,GUIContent.none,GUIStyle.none) && !IsPointerOverUgui(-1)) { Next(); return; }
            }
            if(tall)
            {
                int y=375;
                if(Button(62,y,108,page==0?"下一步":"开始游戏",true)) { Next(); return; }
                if(Button(-62,y,108,testing?"返回选关":"返回"))
                {
                    if(testing) ResetTest(); else Exit();
                }
            }
        }

        void FighterSprite(KungMatch.Fighter f,bool player,int stageOverride=0)
        {
            if(f.Stun>0 && (duel.Tick&1)!=0 && duel.State==KungMatch.Phase.Fight) return;
            int stg=stageOverride>0?stageOverride:duel.Stage;
            bool down=player?duel.Health==0:(stageOverride==0 && duel.Rival==0);
            int frame=f.Pose;
            if(down && player) frame=27;
            if(down && !player && stg==1) frame=6;
            var image=kungImages[player?139054+frame:(140+stg)*1000+frame];
            bool flip=player?f.Facing<0:f.Facing>0;
            float y=player || stg!=1?208:204;
            var rect=new Rect(f.X-120-image.width/2,y-f.Lift-image.height/2,image.width,image.height);
            var old=GUI.color;
            if(player && duel.FireAuraTicks>0) GUI.color=new Color(1f,.68f,.32f,1f);
            else if(player && duel.BarrierTicks>0 && (duel.Tick&1)==0) GUI.color=new Color(.55f,1f,.95f,1f);
            GUI.DrawTextureWithTexCoords(rect,image,flip?new Rect(1,0,-1,1):new Rect(0,0,1,1));
            GUI.color=old;
        }

        void ArcadeText(int x,int y,string value)
        {
            foreach(char c in value)
            {
                int id=c>='0' && c<='9'?6+c-'0':c>='A' && c<='Z'?16+c-'A':0;
                if(id!=0) GUI.DrawTexture(new Rect(x-4,y-4,16,16),kungImages[139000+id]);
                x+=8;
            }
        }

        void DrawKungEnemyName(int stageIdx)
        {
            int idx=Mathf.Clamp(stageIdx,0,11);
            string foeTitle=KungEnemyNames[idx];
            if(kungHudExtras[0]!=null)
            {
                int col=idx/4, row=idx%4;
                // 139/005 is 256x32: 3 columns of 64px (x=0,64,128), 4 rows of 8px
                float u=col*64f/256f;
                float v=1f-(row+1)*8f/32f;
                float rightEdge=112f;
                float drawX=rightEdge-foeTitle.Length*8f;
                GUI.DrawTextureWithTexCoords(new Rect(drawX,32f,64f,8f),kungHudExtras[0],new Rect(u,v,64f/256f,8f/32f));
                return;
            }
            ArcadeText(112-foeTitle.Length*8,32,foeTitle);
        }

        void KungMeter(int hp,bool leftSide)
        {
            int clamped=Mathf.Clamp(hp,0,8);
            float barX=leftSide?-76f:12f;
            const float barY=40f;
            if(kungHudExtras[2]!=null)
                GUI.DrawTexture(new Rect(barX,barY,64f,8f),kungHudExtras[2]);
            else
                Box(new Rect(barX,barY,64f,2f),Color.white);
            if(clamped>0)
            {
                float w=clamped*8f;
                float fillX=leftSide?(barX+64f-w):barX;
                if(kungHudExtras[4]!=null)
                    GUI.DrawTexture(new Rect(fillX,barY+2f,w,6f),kungHudExtras[4]);
                else
                    Box(new Rect(fillX,barY+2f,w,6f),new Color(1f,.48f,.05f,1f));
            }
        }

        void DrawKungPlayerArrow()
        {
            var arrowTex=kungHudExtras[5];
            if(!arrowTex || duel?.Player==null) return;
            // 139/000 is 64x64 with 4x2 16x16 yellow arrows: row0 = Up,UR,Right,DR; row1 = Down,DL,Left,UL
            int idx;
            float ax=pad.X, ay=pad.Y;
            if(ax*ax+ay*ay>.16f)
            {
                float ang=Mathf.Atan2(ax,-ay)*Mathf.Rad2Deg;
                if(ang<0f) ang+=360f;
                idx=Mathf.RoundToInt(ang/45f)%8;
            }
            else idx=duel.Player.Facing>=0?2:6;
            int col=idx%4, row=idx/4;
            float u=col*.25f;
            float v=1f-(row+1)*.25f;
            GUI.DrawTextureWithTexCoords(new Rect(duel.Player.X-120f-6f,225f,12f,12f),arrowTex,new Rect(u,v,.25f,.25f));
        }

        void DrawKungReadyScreen()
        {
            Box(new Rect(-120,0,240,240),Color.black);
            if(duel.TimeLeft<=12)
            {
                string stg=$"STAGE {duel.Stage}";
                ArcadeText(-stg.Length*4,116,stg);
                return;
            }
            ArcadeText(-80,20,"HOT FIGHTING HISTORY");
            ArcadeText(-52,42,"NEXT OPPONENT");
            int baseStage=duel.Stage<=5?1:duel.Stage<=10?6:11;
            int count=baseStage==11?2:5;
            for(int i=0;i<count;i++)
            {
                int s=baseStage+i;
                bool row2=i>=3;
                float cx=count==2?(i==0?-40f:40f):(row2?(i==3?-34f:34f):(-64f+i*64f));
                float nameY=row2?154f:74f;
                float imgY=row2?188f:108f;
                string nm=KungEnemyNames[Mathf.Clamp(s-1,0,11)];
                ArcadeText((int)(cx-nm.Length*4f),(int)nameY,nm);
                if(s==duel.Stage && (duel.TimeLeft&2)!=0) continue; // blink current opponent
                if(s<=duel.Stage && kungImages.TryGetValue((140+s)*1000,out var foeTex))
                {
                    float w=Mathf.Min(42f,foeTex.width);
                    float h=Mathf.Min(42f,foeTex.height);
                    GUI.DrawTexture(new Rect(cx-w*.5f,imgY-h*.5f,w,h),foeTex,ScaleMode.ScaleToFit);
                }
                else if(kungHudExtras[6]!=null)
                {
                    GUI.DrawTexture(new Rect(cx-16f,imgY-16f,32f,32f),kungHudExtras[6],ScaleMode.ScaleToFit);
                }
                else
                {
                    Box(new Rect(cx-12f,imgY-14f,24f,28f),new Color(.88f,.86f,.72f,1f));
                    Text(cx,imgY,"?",14,Color.black,24f);
                }
            }
        }

        void DrawKung()
        {
            if(error!=null)
            {
                int centre=PortraitIntro?240:120;
                Text(0,centre-25,error,11,Color.white);
                if(Button(0,centre+22,100,"返回")) Exit();
                return;
            }
            if(duel==null) { KungIntro(); return; }
            if(kungCabinetLayout!=null)
            {
                int lampClip=companion?.State!=null && (companion.State.Chanting || companion.State.BannerTicks>0) ? 2 :
                    (duel.FireAuraTicks>0 || duel.BarrierTicks>0 || duel.ScoreShift>1 ? 3 : 1);
                kungCabinetLayout.Draw(lampClip,duel.Tick*4,0,120,1f,idx=>idx>=0 && idx<11?kungCabinetTextures[idx]:null);
            }
            if(duel.State==KungMatch.Phase.Ready && !paused && !Over)
            {
                DrawKungReadyScreen();
                return;
            }
            GUI.DrawTextureWithTexCoords(new Rect(-120,0,240,240),kungImages[duel.Stage<=5?139083:139085],
                new Rect(8f/256,16f/256,240f/256,240f/256));
            bestKungScore=Math.Max(bestKungScore,duel.Score);
            ArcadeText(-111,8,"1UP");
            string pScore=duel.Score.ToString();
            ArcadeText(-54-pScore.Length*8,16,pScore);
            string hiScore=bestKungScore.ToString();
            ArcadeText(24-hiScore.Length*8,16,hiScore);
            if(kungHudExtras[1])
            {
                int shownLives=Mathf.Clamp(duel.Stock,0,5);
                for(int s=0;s<shownLives;s++)
                    GUI.DrawTexture(new Rect(-114+s*11,21,10,10),kungHudExtras[1]);
            }
            DrawKungEnemyName(duel.Stage-1);
            KungMeter(duel.Health,true);
            KungMeter(duel.Rival,false);
            foreach(var foe in duel.Enemies) FighterSprite(foe,false);
            if(duel.AmbushSyaorin!=null) FighterSprite(duel.AmbushSyaorin,false,stageOverride:12);
            FighterSprite(duel.Player,true);
            DrawKungPlayerArrow();
            if(duel.IntrusionFlash>0)
                Box(new Rect(-120,0,240,240),new Color(1f,1f,.92f,duel.IntrusionFlash*.28f));
            foreach(var shot in duel.Shots)
            {
                if(duel.Stage==6)
                    Box(new Rect(Mathf.Min(shot.X,duel.Enemies[0].X)-120,223-shot.Height,
                        Mathf.Abs(shot.X-duel.Enemies[0].X),2),Gold);
                var tex=kungImages[duel.Stage==2?142013+shot.Age%4:
                    duel.Stage==6?146008:148009+shot.Age%5];
                GUI.DrawTexture(new Rect(shot.X-128,216-shot.Height,16,16),tex);
            }

            if(Vertical) companion?.DrawMiracleOverlay(new Rect(-120,0,240,240),font);
            if(Vertical && companion?.State?.Unplugged==true)
            {
                DrawUnpluggedOverlay();
                return;
            }

            if(!paused && !Over)
            {
                if(protect) Text(-92,52,"免伤",8,Gold,40);
                if(duel.ScoreShift>1) Text(0,52,"2X SCORE",9,Gold);
                if(duel.State==KungMatch.Phase.Fight) return;
                if(duel.State==KungMatch.Phase.Intrusion)
                {
                    Box(new Rect(-102,88,204,44),new Color(.08f,.02f,.12f,.92f));
                    Text(0,110,"神秘强敌 SYAORIN 乱入！",13,Gold);
                    return;
                }
                Box(new Rect(-94,85,188,duel.State==KungMatch.Phase.Change?88:42),new Color(.03f,.05f,.12f,.9f));
                if(duel.State==KungMatch.Phase.Change)
                {
                    Text(0,105,CanTakeBack?"换你来吗？":NameOfPartner+"准备接手",13,Gold);
                    Box(new Rect(-75,125,150f*duel.TimeLeft/120,3),Mint);
                    if(CanTakeBack && Button(0,153,124,"接手  A",true)) takeBack=true;
                    else if(!CanTakeBack && Button(0,153,124,"自己继续  B")) keepFighting=true;
                }
                else Text(0,106,duel.Health==0?"K.O.":duel.Health==8 && duel.TimeLeft<=8?"PERFECT":"STAGE CLEAR",15,Gold);
                return;
            }
            if(Over && ranking)
            {
                DrawRankingOverlay();
                return;
            }
            if(Over)
            {
                Box(new Rect(-120,0,240,240),Color.black);
                bool won=duel.State==KungMatch.Phase.Won;
                Text(0,42,won?(duel.SyaorinDefeated?"SECRET CLEAR!":"ALL CLEAR"):"GAME OVER",17,Gold);
                string loopTag=duel.LoopCount>0?$"  LOOP {duel.LoopCount+1}":"";
                Text(0,64,"STAGE "+duel.Stage+"   "+(partner>=0?"同玩":"单人")+loopTag,10,Mint);
                Text(0,86,"SCORE   "+duel.Score,13,Color.white);
                string title=testing?"试算排名（不保存）":"SCORE RANKING";
                if(rank>0) title+="  #"+rank;
                if(Button(0,116,184,title)){ranking=true;return;}
                if(won && Button(0,144,184,$"二周目连战 (LOOP {duel.LoopCount+2})",true)) { ContinueNextLoop(); return; }
                if(!won && testing && Button(0,146,184,"重新选关")) { ResetTest(); return; }
                int row=(won || testing)?176:158;
                if(Button(-48,row,88,"再来一局",!won)) { StartRound(); return; }
                if(Button(48,row,88,testing?"退出测试":partner>=0?"返回同行":"退出")) Exit();
                return;
            }
            Box(new Rect(-103,48,206,136),Navy);
            Text(0,70,"暂 停",16,Gold);
            if(Button(0,104,138,"继续",true)) Pause(false);
            if(testing)
            {
                if(Button(-49,144,90,"重新选关")) ResetTest();
                else if(Button(49,144,90,"退出测试")) Exit();
            }
            else if(Button(0,144,138,"退出游戏")) Exit();
        }
    }
}
