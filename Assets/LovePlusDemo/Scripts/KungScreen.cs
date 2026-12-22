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
        readonly Texture2D[] kungHudExtras=new Texture2D[4]; // 0=139/005 NameSheet, 1=139/050 StockIcon, 2=139/051 GageFrame, 3=139/053 MiracleObj
        TwinLayout kungCabinetLayout;
        TwinLayout kungEnemyNameLayout;
        static readonly string[] KungEnemyNames={"WANG","TAO","CHEN","LANG","WU","BUCH","STAR","FAN","FEEDLE","CHAIN","BLUES","SYAORIN"};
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
                        int[] extraIds={5,50,51,53};
                        for(int i=0;i<extraIds.Length;i++)
                        {
                            kungHudExtras[i]=reader.LoadTexture(139,extraIds[i]);
                            if(kungHudExtras[i]) kungHudExtras[i].filterMode=FilterMode.Point;
                        }
                        var mainBytes=reader.LoadLayout(139,"GameMain");
                        if(mainBytes!=null) kungEnemyNameLayout=TwinLayout.Parse(mainBytes,2);
                    }
                    catch { kungEnemyNameLayout=null; }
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
            kungEnemyNameLayout=null;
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
                duel.Step(buffered.Shoot || buffered.Bomb?buffered:pad,takeBack,keepFighting);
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
                GUI.DrawTextureWithTexCoords(new Rect(-104,offset+4,208,156),kungImages[140000],
                    new Rect(96f/512,8f/256,320f/512,240f/256));
                Text(0,offset+172,"单按 B 前拳、A 前踢    配合方向变招",10,Gold);
            }
            else
            {
                if(!tall && kungCabinetLayout!=null)
                    kungCabinetLayout.Draw(0,0,0,120,1f,idx=>idx>=0 && idx<11?kungCabinetTextures[idx]:null);
                Box(new Rect(-120,offset+22,240,136),Color.black);
                GUI.DrawTexture(new Rect(-115,offset+57,230,29),kungImages[154001]);
                Text(0,offset+115,tall?"你先操作，轮到她时会提示交接":"单人挑战",11,Color.white);
            }
            int y=tall?375:208;
            if(Button(62,y,108,page==0?"下一步":"开始游戏",true)) { Next(); return; }
            if(Button(-62,y,108,testing?"返回选关":"返回"))
            {
                if(testing) ResetTest(); else Exit();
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
            float y=player || stg!=1?216:212;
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

        void KungMeter(int hp,int sign,int filled)
        {
            for(int i=0;i<8;i++)
                GUI.DrawTexture(new Rect(sign*(24+12*i)-8,36,16,16),kungImages[139000+(i<hp?filled:2)]);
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
            GUI.DrawTextureWithTexCoords(new Rect(-120,0,240,240),kungImages[duel.Stage<=5?139083:139085],
                new Rect(8f/256,16f/256,240f/256,240f/256));
            bestKungScore=Math.Max(bestKungScore,duel.Score);
            ArcadeText(-36,8,"HI");
            ArcadeText(-36,18,bestKungScore.ToString("D7"));
            ArcadeText(-112,8,"1P");
            ArcadeText(-112,18,duel.Score.ToString("D7"));
            ArcadeText(52,8,duel.LoopCount>0?$"L{duel.LoopCount+1} STG {duel.Stage}":"STAGE "+duel.Stage);
            if(kungHudExtras[1])
            {
                for(int s=0;s<Mathf.Min(5,duel.Stock);s++)
                    GUI.DrawTexture(new Rect(52+s*11,13,10,10),kungHudExtras[1]);
                if(duel.Stock>5) ArcadeText(52,18,"LIFE "+duel.Stock);
            }
            else ArcadeText(56,18,"LIFE "+duel.Stock);
            string foeTitle=KungEnemyNames[Mathf.Clamp(duel.Stage-1,0,11)];
            if(kungEnemyNameLayout==null || !kungEnemyNameLayout.Draw(Mathf.Clamp(duel.Stage-1,0,11),0,82,29,1f,idx=>idx==5?kungHudExtras[0]:null))
                ArcadeText(112-foeTitle.Length*8,30,foeTitle);
            KungMeter(duel.Health,-1,4);
            KungMeter(duel.Rival,1,1);
            foreach(var foe in duel.Enemies) FighterSprite(foe,false);
            if(duel.AmbushSyaorin!=null) FighterSprite(duel.AmbushSyaorin,false,stageOverride:12);
            FighterSprite(duel.Player,true);
            if(duel.IntrusionFlash>0)
                Box(new Rect(-120,0,240,240),new Color(1f,1f,.92f,duel.IntrusionFlash*.28f));
            foreach(var shot in duel.Shots)
            {
                if(duel.Stage==6)
                    Box(new Rect(Mathf.Min(shot.X,duel.Enemies[0].X)-120,231-shot.Height,
                        Mathf.Abs(shot.X-duel.Enemies[0].X),2),Gold);
                var tex=kungImages[duel.Stage==2?142013+shot.Age%4:
                    duel.Stage==6?146008:148009+shot.Age%5];
                GUI.DrawTexture(new Rect(shot.X-128,224-shot.Height,16,16),tex);
            }

            if(Vertical) companion?.DrawMiracleOverlay(new Rect(-120,0,240,240),font);
            if(Vertical && companion?.State?.Unplugged==true)
            {
                PortraitPanel();
                CompanionCaption();
                DrawUnpluggedOverlay();
                return;
            }

            if(Vertical)
            {
                PortraitPanel();
                CompanionCaption();
                Box(new Rect(-148,243,94,20),Navy);
                Text(-101,253,(duel.Assisted?NameOfPartner:"你")+"在操作",10,Mint);
                if(!paused && !Over && testing && companion?.Ready==true && companion.HasDialogueBackend && !companion.Chat.Asking &&
                   duel.State==KungMatch.Phase.Fight)
                {
                    if(Button(-111,279,64,"问答测试")) companion.TryAskQuestion(true);
                    if(Button(-43,279,64,"奇迹测试")) OnKungMiracleCandidate(1);
                }
                if(testWarning!=null) Text(40,253,testWarning,9,Gold);
            }
            if(!paused && !Over)
            {
                Controls();
                if(protect) Text(Vertical?-134:-171,47,"免伤",9,Gold);
                if(duel.ScoreShift>1) Text(0,47,"2X SCORE",9,Gold);
                if(Button(Vertical?0:-175,Vertical?469:83,60,"暂停")) { Pause(true); return; }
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
                    else if(!CanTakeBack && Button(0,153,124,"自己继续")) keepFighting=true;
                }
                else Text(0,106,duel.State==KungMatch.Phase.Ready?"READY":duel.Health==0?"K.O.":duel.Health==8 && duel.TimeLeft<=8?"PERFECT":"STAGE CLEAR",15,Gold);
                return;
            }
            if(Over && ranking)
            {
                DrawRankingOverlay();
                return;
            }
            if(Over)
            {
                Box(new Rect(-111,16,222,208),new Color(.025f,.065f,.14f,.97f));
                bool won=duel.State==KungMatch.Phase.Won;
                Text(0,38,won?(duel.SyaorinDefeated?"SECRET CLEAR!":"ALL CLEAR"):"GAME OVER",17,Gold);
                string loopTag=duel.LoopCount>0?$"  LOOP {duel.LoopCount+1}":"";
                Text(0,58,"第 "+duel.Stage+" 战   "+(partner>=0?"同玩":"单人")+loopTag,10,Mint);
                Text(0,80,"SCORE    "+duel.Score.ToString("D7"),14,Color.white);
                string title=testing?"试算排名（不保存）":"排行榜";
                if(rank>0) title+="   第 "+rank+" 名";
                if(Button(0,110,190,title)){ranking=true;return;}
                if(won && Button(0,138,190,$"二周目连战 (LOOP {duel.LoopCount+2})",true)) { ContinueNextLoop(); return; }
                if(!won && testing && Button(0,140,190,"重新选关")) { ResetTest(); return; }
                int row=(won || testing)?170:152;
                if(Button(-50,row,92,"再来一局",!won)) { StartRound(); return; }
                if(Button(50,row,92,testing?"退出测试":partner>=0?"返回同行":"退出")) Exit();
                return;
            }
            Box(new Rect(-103,48,206,148),Navy);
            Text(0,68,"暂 停",16,Gold);
            if(Button(0,98,138,"继续",true)) Pause(false);
            if(Button(0,126,138,floatingStick?"摇杆：浮动跟随":"摇杆：固定圆心")) ToggleFloatingStick();
            if(testing)
            {
                if(Button(-49,156,90,"重新选关")) ResetTest();
                else if(Button(49,156,90,"退出测试")) Exit();
            }
            else if(Button(0,156,138,"退出游戏")) Exit();
        }
    }
}
