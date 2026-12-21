using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LovePlus.Demo.Bee
{
    public sealed partial class TwinHost
    {
        bool kung, takeBack;
        int bestKungScore;
        KungMatch duel;
        TwinFlight.Pad buffered;
        readonly Dictionary<int,Texture2D> kungImages=new Dictionary<int,Texture2D>();
        static readonly int[] StageSizes={9,17,16,12,9,9,8,14,15,8,11,11};
        static readonly Rect TakeBackArea=new Rect(-62,139,124,28);
        bool CanTakeBack=>duel!=null && duel.State==KungMatch.Phase.Change && duel.Assisted;

        void LoadKung()
        {
            art=new TwinArt();
            art.LoadDisc();
            try
            {
                // Only consult the active player's image index. No supplementary
                // archive or per-device path is needed for the fighting game.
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
        }

        void UpdateKung()
        {
            // Preserve short taps even when the rendering rate exceeds the
            // simulation rate. Save the direction sampled with the press.
            if(pad.Shoot || pad.Bomb) buffered=pad;
            // A tap that ends before the next combat tick still counts.
            // Clear it after the first step, including catch-up frames.
            const float step=1f/15;
            while(accumulator>=step && !duel.Over)
            {
                duel.Step(buffered.Shoot || buffered.Bomb?buffered:pad,takeBack);
                takeBack=false;
                buffered=default;
                accumulator-=step;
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

        // The 32px and 64px cells are both centred on the same 32px
        // fighting grid. Wider cells include transparent weapon margins.
        void FighterSprite(KungMatch.Fighter f,bool player)
        {
            if(f.Stun>0 && (duel.Tick&1)!=0 && duel.State==KungMatch.Phase.Fight) return;
            bool down=player?duel.Health==0:duel.Rival==0;
            int frame=f.Pose;
            if(down && player) frame=27;
            if(down && !player && duel.Stage==1) frame=6;
            var image=kungImages[player?139054+frame:(140+duel.Stage)*1000+frame];
            bool flip=player?f.Facing<0:f.Facing>0;
            float y=player || duel.Stage!=1?216:212;
            var rect=new Rect(f.X-120-image.width/2,y-f.Lift-image.height/2,image.width,image.height);
            GUI.DrawTextureWithTexCoords(rect,image,flip?new Rect(1,0,-1,1):new Rect(0,0,1,1));
        }

        // The first ten glyphs are digits, then A through Z. Each tile
        // has four transparent pixels of padding on each side.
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
            GUI.DrawTextureWithTexCoords(new Rect(-120,0,240,240),kungImages[duel.Stage<=5?139083:139085],
                new Rect(8f/256,16f/256,240f/256,240f/256));
            bestKungScore=Math.Max(bestKungScore,duel.Score);
            ArcadeText(-36,18,bestKungScore.ToString("D7"));
            ArcadeText(-112,8,"1P");
            ArcadeText(-112,18,duel.Score.ToString("D7"));
            ArcadeText(56,8,"STAGE "+duel.Stage);
            ArcadeText(56,18,"LIFE "+duel.Stock);
            ArcadeText(88,32,"COM");
            KungMeter(duel.Health,-1,4);
            KungMeter(duel.Rival,1,1);
            foreach(var foe in duel.Enemies) FighterSprite(foe,false);
            FighterSprite(duel.Player,true);
            foreach(var shot in duel.Shots)
            {
                if(duel.Stage==6)
                    Box(new Rect(Mathf.Min(shot.X,duel.Enemies[0].X)-120,231-shot.Height,
                        Mathf.Abs(shot.X-duel.Enemies[0].X),2),Gold);
                var tex=kungImages[duel.Stage==2?142013+shot.Age%4:
                    duel.Stage==6?146008:148009+shot.Age%5];
                GUI.DrawTexture(new Rect(shot.X-128,224-shot.Height,16,16),tex);
            }
            if(Vertical)
            {
                PortraitPanel();
                CompanionCaption();
                Box(new Rect(-148,243,94,20),Navy);
                Text(-101,253,(duel.Assisted?NameOfPartner:"你")+"在操作",10,Mint);
                if(testWarning!=null) Text(40,253,testWarning,9,Navy);
            }
            if(!paused && !Over)
            {
                Controls();
                if(protect) Text(Vertical?-134:-171,47,"免伤",9,Gold);
                if(Button(Vertical?0:-175,Vertical?469:83,60,"暂停")) { Pause(true); return; }
                if(duel.State==KungMatch.Phase.Fight) return;
                Box(new Rect(-94,85,188,duel.State==KungMatch.Phase.Change?88:42),new Color(.03f,.05f,.12f,.9f));
                if(duel.State==KungMatch.Phase.Change)
                {
                    Text(0,105,CanTakeBack?"换你来吗？":NameOfPartner+"准备接手",13,Gold);
                    Box(new Rect(-75,125,150f*duel.TimeLeft/120,3),Mint);
                    if(CanTakeBack && Button(0,153,124,"接手  A",true)) takeBack=true;
                }
                else Text(0,106,duel.State==KungMatch.Phase.Ready?"READY":duel.Health==0?"K.O.":duel.Health==8 && duel.TimeLeft<=8?"PERFECT":"STAGE CLEAR",15,Gold);
                return;
            }
            Box(new Rect(-103,49,206,174),Navy);
            Text(0,69,paused?"暂停":duel.Health>0?"通关":"GAME OVER",16,Gold);
            Text(0,92,"第 "+duel.Stage+" 战     得分 "+duel.Score,10,Color.white);
            if(Button(0,120,138,paused?"继续":"再来一局",true))
            {
                if(paused) Pause(false); else StartRound();
                return;
            }
            if(testing && Button(0,155,138,"重新选关")) { ResetTest(); return; }
            if(Button(0,testing?190:161,138,"退出游戏")) Exit();
        }
    }
}
